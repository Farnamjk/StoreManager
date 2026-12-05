using Microsoft.EntityFrameworkCore;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.Services;

public interface IOrderService
{
    Task<PagedResult<OrderReadDto>> ListAsync(OrderQuery query, CancellationToken ct = default);
    Task<OrderReadDto> GetByIdAsync(int id, CancellationToken ct = default);
    Task<OrderReadDto> CreateAsync(CreateOrderDto dto, CancellationToken ct = default);
    Task<OrderReadDto> UpdateStatusAsync(int id, UpdateOrderDto dto, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);
}

public class OrderQuery : PagedQuery
{
    public int? CustomerId { get; set; }
    public OrderStatus? Status { get; set; }
}

public class OrderService(
    IAppDbContext db,
    ICouponService? coupons = null,
    INotificationService? notifications = null,
    ICacheService? cache = null) : IOrderService
{
    public async Task<PagedResult<OrderReadDto>> ListAsync(OrderQuery query, CancellationToken ct = default)
    {
        var q = db.Orders
            .Include(o => o.Customer)
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .AsQueryable();

        if (query.CustomerId is not null)
            q = q.Where(o => o.CustomerId == query.CustomerId.Value);

        if (query.Status is not null)
            q = q.Where(o => o.Status == query.Status.Value);

        q = query.SortDir.ToLowerInvariant() == "desc"
            ? q.OrderByDescending(o => o.OrderDate)
            : q.OrderBy(o => o.OrderDate);

        var total = await q.CountAsync(ct);
        var items = await q
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(ct);

        return new PagedResult<OrderReadDto>
        {
            Items = items.Select(ToDto).ToList(),
            TotalCount = total,
            Page = query.Page,
            PageSize = query.PageSize
        };
    }

    public async Task<OrderReadDto> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var order = await LoadOrderAsync(id, ct);
        return ToDto(order);
    }

    /// <summary>
    /// Creates an order atomically: stock decrement + order + items are
    /// wrapped in one explicit database transaction, so a failure anywhere
    /// rolls everything back (no half-created orders, no lost stock).
    /// </summary>
    public async Task<OrderReadDto> CreateAsync(CreateOrderDto dto, CancellationToken ct = default)
    {
        await using var tx = await db.BeginTransactionAsync(ct);
        try
        {
            var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == dto.CustomerId, ct)
                ?? throw new InvalidOperationException($"Customer {dto.CustomerId} does not exist.");

            // Load all requested products up front so the whole order is validated
            // before any stock is touched (all-or-nothing).
            var productIds = dto.Items.Select(i => i.ProductId).Distinct().ToList();
            var products = await db.Products
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, ct);

            foreach (var item in dto.Items)
            {
                if (!products.TryGetValue(item.ProductId, out var product))
                    throw new InvalidOperationException($"Product {item.ProductId} does not exist.");

                if (product.StockQuantity < item.Quantity)
                    throw new InvalidOperationException(
                        $"Insufficient stock for '{product.Name}' (SKU {product.Sku}): " +
                        $"requested {item.Quantity}, available {product.StockQuantity}.");
            }

            var order = new Order
            {
                CustomerId = customer.Id,
                OrderDate = DateTime.UtcNow,
                Status = OrderStatus.Pending
            };

            foreach (var item in dto.Items)
            {
                var product = products[item.ProductId];
                product.StockQuantity -= item.Quantity; // decrement stock

                order.Items.Add(new OrderItem
                {
                    ProductId = product.Id,
                    Quantity = item.Quantity,
                    UnitPrice = product.Price
                });
            }

            var subtotal = order.Items.Sum(i => i.LineTotal);

            // A coupon code is optional; when given it is validated here and
            // the discount is applied to this order only.
            if (!string.IsNullOrWhiteSpace(dto.CouponCode))
            {
                if (coupons is null)
                    throw new InvalidOperationException("Coupons are not available.");

                var (coupon, discount) = await coupons.ApplyAsync(dto.CouponCode, subtotal, ct);
                order.CouponCode = coupon.Code;
                order.DiscountAmount = discount;
                coupon.TimesUsed++; // same transaction: saved together below
            }

            order.TotalAmount = subtotal - order.DiscountAmount;

            db.Orders.Add(order);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            // Stock changed: cached product reads (list + single) are stale.
            if (cache is not null)
                await cache.RemoveByPrefixAsync(CacheKeys.Products, ct);

            if (notifications is not null)
                await notifications.NotifyAdminsAsync(
                    $"New order #{order.Id}",
                    $"Customer {customer.FullName} placed an order for {order.TotalAmount:0.00}.",
                    "OrderCreated", order.Id, ct);

            return await GetByIdAsync(order.Id, ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<OrderReadDto> UpdateStatusAsync(int id, UpdateOrderDto dto, CancellationToken ct = default)
    {
        var order = await db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new KeyNotFoundException($"Order {id} was not found.");

        if (order.Status == OrderStatus.Cancelled)
            throw new InvalidOperationException($"Order {id} is cancelled and its status cannot change.");

        // Optimistic concurrency: a stale RowVersion fails with 409.
        if (dto.RowVersion is not null)
            db.Entry(order).Property(o => o.RowVersion).OriginalValue = dto.RowVersion;

        order.Status = dto.Status;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(
                $"Order {id} was changed by someone else. Reload it and try again.", ex);
        }

        if (notifications is not null)
            await notifications.NotifyAdminsAsync(
                $"Order #{order.Id} is now {order.Status}",
                $"Order #{order.Id} status changed to {order.Status}.",
                "OrderStatus", order.Id, ct);

        return await GetByIdAsync(id, ct);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var tx = await db.BeginTransactionAsync(ct);
        try
        {
            var order = await LoadOrderAsync(id, ct);

            // Deleting an order returns the reserved items to stock
            // (even if a product was soft-deleted since the order was placed).
            foreach (var item in order.Items)
            {
                var product = await db.Products.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(p => p.Id == item.ProductId, ct);
                if (product is not null)
                    product.StockQuantity += item.Quantity;
            }

            db.Orders.Remove(order);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            // Stock was returned: cached product reads are stale.
            if (cache is not null)
                await cache.RemoveByPrefixAsync(CacheKeys.Products, ct);
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private async Task<Order> LoadOrderAsync(int id, CancellationToken ct)
    {
        return await db.Orders
            .Include(o => o.Customer)
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new KeyNotFoundException($"Order {id} was not found.");
    }

    private static OrderReadDto ToDto(Order o) => new(
        o.Id,
        o.CustomerId,
        o.Customer?.FullName,
        o.OrderDate,
        o.Status.ToString(),
        o.TotalAmount,
        o.Items.Select(i => new OrderItemReadDto(
            i.Id, i.ProductId, i.Product?.Name, i.Quantity, i.UnitPrice, i.LineTotal))
            .ToList(),
        o.RowVersion,
        o.DiscountAmount,
        o.CouponCode,
        o.PaymentStatus.ToString());
}
