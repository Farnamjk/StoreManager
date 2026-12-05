using Microsoft.EntityFrameworkCore;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.Services;

public interface IInventoryService
{
    Task<PagedResult<ProductReadDto>> GetLowStockAsync(PagedQuery query, CancellationToken ct = default);
    Task<StockAdjustmentReadDto> AdjustStockAsync(int productId, int quantityChange, string reason, string createdBy, CancellationToken ct = default);
    Task<PagedResult<StockAdjustmentReadDto>> ListAdjustmentsAsync(int productId, PagedQuery query, CancellationToken ct = default);
}

public class InventoryService(IAppDbContext db, ICacheService? cache = null) : IInventoryService
{
    public async Task<PagedResult<ProductReadDto>> GetLowStockAsync(PagedQuery query, CancellationToken ct = default)
    {
        var q = db.Products
            .Include(p => p.Category)
            .Where(p => p.StockQuantity <= p.LowStockThreshold)
            .OrderBy(p => p.StockQuantity);

        var total = await q.CountAsync(ct);
        var items = await q
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(p => new ProductReadDto(
                p.Id, p.Name, p.Description, p.Sku, p.Price, p.StockQuantity,
                p.CategoryId, p.Category != null ? p.Category.Name : null,
                p.CreatedAt, p.RowVersion, p.ImageUrl))
            .ToListAsync(ct);

        return new PagedResult<ProductReadDto>
        {
            Items = items, TotalCount = total, Page = query.Page, PageSize = query.PageSize
        };
    }

    /// <summary>
    /// Adjusts stock and records the change as a StockAdjustment (audit trail).
    /// Positive change = restock, negative = correction/write-off. The
    /// resulting stock can never go below zero.
    /// </summary>
    public async Task<StockAdjustmentReadDto> AdjustStockAsync(int productId, int quantityChange, string reason, string createdBy, CancellationToken ct = default)
    {
        if (quantityChange == 0)
            throw new InvalidOperationException("Quantity change cannot be zero.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("A reason is required for a stock adjustment.");

        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, ct)
            ?? throw new KeyNotFoundException($"Product {productId} was not found.");

        var newStock = product.StockQuantity + quantityChange;
        if (newStock < 0)
            throw new InvalidOperationException(
                $"Cannot remove {-quantityChange} units from '{product.Name}': only {product.StockQuantity} in stock.");

        product.StockQuantity = newStock;
        product.UpdatedAt = DateTime.UtcNow;

        var adjustment = new StockAdjustment
        {
            ProductId = product.Id,
            QuantityChange = quantityChange,
            Reason = reason.Trim(),
            CreatedBy = createdBy
        };
        db.StockAdjustments.Add(adjustment);
        await db.SaveChangesAsync(ct);

        // Stock changed: cached product reads are stale.
        if (cache is not null)
            await cache.RemoveByPrefixAsync(CacheKeys.Products, ct);

        return new StockAdjustmentReadDto(
            adjustment.Id, product.Id, product.Name, adjustment.QuantityChange,
            adjustment.Reason, adjustment.CreatedBy, adjustment.CreatedAt);
    }

    public async Task<PagedResult<StockAdjustmentReadDto>> ListAdjustmentsAsync(int productId, PagedQuery query, CancellationToken ct = default)
    {
        var q = db.StockAdjustments
            .Include(s => s.Product)
            .Where(s => s.ProductId == productId)
            .OrderByDescending(s => s.CreatedAt);

        var total = await q.CountAsync(ct);
        var items = await q
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(s => new StockAdjustmentReadDto(
                s.Id, s.ProductId, s.Product != null ? s.Product.Name : null,
                s.QuantityChange, s.Reason, s.CreatedBy, s.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<StockAdjustmentReadDto>
        {
            Items = items, TotalCount = total, Page = query.Page, PageSize = query.PageSize
        };
    }
}
