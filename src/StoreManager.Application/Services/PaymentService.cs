using Microsoft.EntityFrameworkCore;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.Services;

public interface IPaymentService
{
    /// <summary>Charges an order through the gateway (authorize + capture). Order must be Pending and Unpaid.</summary>
    Task<OrderReadDto> PayAsync(int orderId, CancellationToken ct = default);

    /// <summary>Refunds a captured payment. Order must be Paid; the order is cancelled by the refund.</summary>
    Task<OrderReadDto> RefundAsync(int orderId, CancellationToken ct = default);

    Task<IReadOnlyList<PaymentReadDto>> ListForOrderAsync(int orderId, CancellationToken ct = default);
}

public class PaymentService(
    IAppDbContext db,
    IPaymentGateway gateway,
    INotificationService? notifications = null) : IPaymentService
{
    public async Task<OrderReadDto> PayAsync(int orderId, CancellationToken ct = default)
    {
        var order = await db.Orders
            .Include(o => o.Customer)
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new KeyNotFoundException($"Order {orderId} was not found.");

        if (order.Status == OrderStatus.Cancelled)
            throw new InvalidOperationException($"Order {orderId} is cancelled and cannot be paid.");
        if (order.PaymentStatus == PaymentStatus.Captured)
            throw new InvalidOperationException($"Order {orderId} is already paid.");

        // Authorize first, then capture — the two-step flow a real gateway uses.
        var auth = await gateway.AuthorizeAsync(order.TotalAmount, ct);
        if (!auth.Success)
        {
            await RecordPaymentAsync(order, auth, PaymentStatus.Failed, ct);
            throw new InvalidOperationException($"Payment authorization failed: {auth.ErrorMessage ?? "gateway error"}");
        }

        var capture = await gateway.CaptureAsync(auth.TransactionId, order.TotalAmount, ct);
        if (!capture.Success)
        {
            await RecordPaymentAsync(order, capture, PaymentStatus.Failed, ct);
            throw new InvalidOperationException($"Payment capture failed: {capture.ErrorMessage ?? "gateway error"}");
        }

        await RecordPaymentAsync(order, capture, PaymentStatus.Captured, ct);
        order.PaymentStatus = PaymentStatus.Captured;
        order.Status = OrderStatus.Paid;
        await db.SaveChangesAsync(ct);

        if (notifications is not null)
            await notifications.NotifyAdminsAsync(
                $"Order #{order.Id} paid",
                $"Payment of {order.TotalAmount:0.00} captured via {gateway.ProviderName} (txn {capture.TransactionId}).",
                "Payment", order.Id, ct);

        return await LoadDtoAsync(order.Id, ct);
    }

    public async Task<OrderReadDto> RefundAsync(int orderId, CancellationToken ct = default)
    {
        var order = await db.Orders
            .Include(o => o.Customer)
            .Include(o => o.Items).ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId, ct)
            ?? throw new KeyNotFoundException($"Order {orderId} was not found.");

        if (order.PaymentStatus != PaymentStatus.Captured)
            throw new InvalidOperationException(
                $"Order {orderId} has no captured payment to refund (payment status: {order.PaymentStatus}).");

        var capture = await db.Payments
            .Where(p => p.OrderId == orderId && p.Status == PaymentStatus.Captured)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"Order {orderId} has no captured payment record.");

        var refund = await gateway.RefundAsync(capture.TransactionId, order.TotalAmount, ct);
        if (!refund.Success)
            throw new InvalidOperationException($"Refund failed: {refund.ErrorMessage ?? "gateway error"}");

        await RecordPaymentAsync(order, refund, PaymentStatus.Refunded, ct);
        order.PaymentStatus = PaymentStatus.Refunded;
        order.Status = OrderStatus.Cancelled; // a refunded order is cancelled
        await db.SaveChangesAsync(ct);

        if (notifications is not null)
            await notifications.NotifyAdminsAsync(
                $"Order #{order.Id} refunded",
                $"Payment of {order.TotalAmount:0.00} refunded via {gateway.ProviderName} (txn {refund.TransactionId}).",
                "Payment", order.Id, ct);

        return await LoadDtoAsync(order.Id, ct);
    }

    public async Task<IReadOnlyList<PaymentReadDto>> ListForOrderAsync(int orderId, CancellationToken ct = default)
    {
        if (!await db.Orders.AnyAsync(o => o.Id == orderId, ct))
            throw new KeyNotFoundException($"Order {orderId} was not found.");

        return await db.Payments
            .Where(p => p.OrderId == orderId)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new PaymentReadDto(
                p.Id, p.OrderId, p.Provider, p.TransactionId, p.Amount,
                p.Status.ToString(), p.CreatedAt))
            .ToListAsync(ct);
    }

    private async Task RecordPaymentAsync(Order order, GatewayResult result, PaymentStatus status, CancellationToken ct)
    {
        db.Payments.Add(new Payment
        {
            OrderId = order.Id,
            Provider = gateway.ProviderName,
            TransactionId = result.TransactionId,
            Amount = order.TotalAmount,
            Status = status
        });
        await db.SaveChangesAsync(ct);
    }

    private async Task<OrderReadDto> LoadDtoAsync(int orderId, CancellationToken ct)
    {
        var o = await db.Orders
            .Include(x => x.Customer)
            .Include(x => x.Items).ThenInclude(i => i.Product)
            .FirstAsync(x => x.Id == orderId, ct);
        return new OrderReadDto(
            o.Id, o.CustomerId, o.Customer?.FullName, o.OrderDate, o.Status.ToString(),
            o.TotalAmount,
            o.Items.Select(i => new OrderItemReadDto(
                i.Id, i.ProductId, i.Product?.Name, i.Quantity, i.UnitPrice, i.LineTotal)).ToList(),
            o.RowVersion, o.DiscountAmount, o.CouponCode, o.PaymentStatus.ToString());
    }
}
