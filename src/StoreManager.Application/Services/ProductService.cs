using Microsoft.EntityFrameworkCore;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.Services;

public interface IProductService
{
    Task<PagedResult<ProductReadDto>> ListAsync(ProductQuery query, CancellationToken ct = default);
    Task<ProductReadDto> GetByIdAsync(int id, CancellationToken ct = default);
    Task<ProductReadDto> CreateAsync(CreateProductDto dto, CancellationToken ct = default);
    Task<ProductReadDto> UpdateAsync(int id, UpdateProductDto dto, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);
    Task<ProductReadDto> RestoreAsync(int id, CancellationToken ct = default);

    /// <summary>Sets the public image URL after a successful image upload.</summary>
    Task<ProductReadDto> SetImageUrlAsync(int id, string imageUrl, CancellationToken ct = default);
}

public class ProductQuery : PagedQuery
{
    public int? CategoryId { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
}

public class ProductService(IAppDbContext db, ICacheService? cache = null) : IProductService
{
    private const string CachePrefix = CacheKeys.Products;

    public async Task<PagedResult<ProductReadDto>> ListAsync(ProductQuery query, CancellationToken ct = default)
    {
        var cacheKey = $"{CachePrefix}list:p{query.Page}s{query.PageSize}" +
            $"q={query.Search ?? ""}c={query.CategoryId?.ToString() ?? ""}" +
            $"min={query.MinPrice?.ToString() ?? ""}max={query.MaxPrice?.ToString() ?? ""}" +
            $"sort={query.SortBy ?? ""}:{query.SortDir}";

        if (cache is not null)
        {
            var cached = await cache.GetAsync<PagedResult<ProductReadDto>>(cacheKey, ct);
            if (cached is not null)
                return cached;
        }

        var result = await ListFromDbAsync(query, ct);

        if (cache is not null)
            await cache.SetAsync(cacheKey, result, TimeSpan.FromMinutes(1), ct);

        return result;
    }

    private async Task<PagedResult<ProductReadDto>> ListFromDbAsync(ProductQuery query, CancellationToken ct = default)
    {
        var q = db.Products.Include(p => p.Category).AsQueryable();

        if (query.CategoryId is not null)
            q = q.Where(p => p.CategoryId == query.CategoryId.Value);

        if (query.MinPrice is not null)
            q = q.Where(p => p.Price >= query.MinPrice.Value);

        if (query.MaxPrice is not null)
            q = q.Where(p => p.Price <= query.MaxPrice.Value);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = $"%{query.Search.Trim()}%";
            // EF.Functions.Like maps to SQLite LIKE, which is case-insensitive
            // for ASCII (plain Contains() would be case-sensitive on SQLite).
            // Search covers name, description and SKU.
            q = q.Where(p => EF.Functions.Like(p.Name, s)
                || EF.Functions.Like(p.Description, s)
                || EF.Functions.Like(p.Sku, s));
        }

        q = (query.SortBy?.ToLowerInvariant(), query.SortDir.ToLowerInvariant()) switch
        {
            ("price", "desc") => q.OrderByDescending(p => p.Price),
            ("price", _) => q.OrderBy(p => p.Price),
            ("stock", "desc") => q.OrderByDescending(p => p.StockQuantity),
            ("stock", _) => q.OrderBy(p => p.StockQuantity),
            ("createdat", "desc") => q.OrderByDescending(p => p.CreatedAt),
            ("createdat", _) => q.OrderBy(p => p.CreatedAt),
            ("name", "desc") => q.OrderByDescending(p => p.Name),
            _ => q.OrderBy(p => p.Name),
        };

        var total = await q.CountAsync(ct);
        var items = await q
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(p => new ProductReadDto(
                p.Id, p.Name, p.Description, p.Sku, p.Price, p.StockQuantity,
                p.CategoryId, p.Category != null ? p.Category.Name : null, p.CreatedAt, p.RowVersion, p.ImageUrl))
            .ToListAsync(ct);

        return new PagedResult<ProductReadDto>
        {
            Items = items, TotalCount = total, Page = query.Page, PageSize = query.PageSize
        };
    }

    public async Task<ProductReadDto> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var cacheKey = $"{CachePrefix}{id}";
        if (cache is not null)
        {
            var cached = await cache.GetAsync<ProductReadDto>(cacheKey, ct);
            if (cached is not null)
                return cached;
        }

        var p = await db.Products.Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Product {id} was not found.");

        var dto = ToDto(p);
        if (cache is not null)
            await cache.SetAsync(cacheKey, dto, TimeSpan.FromMinutes(1), ct);
        return dto;
    }

    public async Task<ProductReadDto> CreateAsync(CreateProductDto dto, CancellationToken ct = default)
    {
        await EnsureCategoryExists(dto.CategoryId, ct);
        await EnsureSkuUnique(dto.Sku, null, ct);

        var product = new Product
        {
            Name = dto.Name,
            Description = dto.Description,
            Sku = dto.Sku,
            Price = dto.Price,
            StockQuantity = dto.StockQuantity,
            CategoryId = dto.CategoryId
        };

        db.Products.Add(product);
        await db.SaveChangesAsync(ct);
        await InvalidateCacheAsync(ct);
        return await GetByIdAsync(product.Id, ct);
    }

    public async Task<ProductReadDto> UpdateAsync(int id, UpdateProductDto dto, CancellationToken ct = default)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Product {id} was not found.");

        await EnsureCategoryExists(dto.CategoryId, ct);
        await EnsureSkuUnique(dto.Sku, id, ct);

        // Optimistic concurrency: when the client sends the RowVersion it read,
        // EF Core fails the update (409) if the row changed since then.
        if (dto.RowVersion is not null)
            db.Entry(product).Property(p => p.RowVersion).OriginalValue = dto.RowVersion;

        product.Name = dto.Name;
        product.Description = dto.Description;
        product.Sku = dto.Sku;
        product.Price = dto.Price;
        product.StockQuantity = dto.StockQuantity;
        product.CategoryId = dto.CategoryId;
        product.UpdatedAt = DateTime.UtcNow;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException(
                $"Product {id} was changed by someone else. Reload it and try again.", ex);
        }

        await InvalidateCacheAsync(ct);
        return await GetByIdAsync(id, ct);
    }

    /// <summary>Soft delete: the row stays in the database, hidden by a query filter.</summary>
    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Product {id} was not found.");

        product.IsDeleted = true;
        product.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await InvalidateCacheAsync(ct);
    }

    public async Task<ProductReadDto> RestoreAsync(int id, CancellationToken ct = default)
    {
        var product = await db.Products.IgnoreQueryFilters()
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Product {id} was not found.");

        if (!product.IsDeleted)
            throw new InvalidOperationException($"Product {id} is not deleted.");

        product.IsDeleted = false;
        product.DeletedAt = null;
        await db.SaveChangesAsync(ct);
        await InvalidateCacheAsync(ct);
        return ToDto(product);
    }

    public async Task<ProductReadDto> SetImageUrlAsync(int id, string imageUrl, CancellationToken ct = default)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Product {id} was not found.");

        product.ImageUrl = imageUrl;
        product.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await InvalidateCacheAsync(ct);
        return await GetByIdAsync(id, ct);
    }

    /// <summary>Every write drops all cached product reads (list + single).</summary>
    private async Task InvalidateCacheAsync(CancellationToken ct)
    {
        if (cache is not null)
            await cache.RemoveByPrefixAsync(CachePrefix, ct);
    }

    private async Task EnsureCategoryExists(int categoryId, CancellationToken ct)
    {
        if (!await db.Categories.AnyAsync(c => c.Id == categoryId, ct))
            throw new InvalidOperationException($"Category {categoryId} does not exist.");
    }

    private async Task EnsureSkuUnique(string sku, int? excludeId, CancellationToken ct)
    {
        var exists = await db.Products.AnyAsync(
            p => p.Sku == sku && (excludeId == null || p.Id != excludeId.Value), ct);
        if (exists)
            throw new InvalidOperationException($"A product with SKU '{sku}' already exists.");
    }

    private static ProductReadDto ToDto(Product p) => new(
        p.Id, p.Name, p.Description, p.Sku, p.Price, p.StockQuantity,
        p.CategoryId, p.Category?.Name, p.CreatedAt, p.RowVersion, p.ImageUrl);
}
