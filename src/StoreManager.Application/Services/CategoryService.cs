using Microsoft.EntityFrameworkCore;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.Services;

public interface ICategoryService
{
    Task<PagedResult<CategoryReadDto>> ListAsync(PagedQuery query, CancellationToken ct = default);
    Task<CategoryReadDto> GetByIdAsync(int id, CancellationToken ct = default);
    Task<CategoryReadDto> CreateAsync(CreateCategoryDto dto, CancellationToken ct = default);
    Task<CategoryReadDto> UpdateAsync(int id, UpdateCategoryDto dto, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);
    Task<CategoryReadDto> RestoreAsync(int id, CancellationToken ct = default);
}

public class CategoryService(IAppDbContext db) : ICategoryService
{
    public async Task<PagedResult<CategoryReadDto>> ListAsync(PagedQuery query, CancellationToken ct = default)
    {
        var q = db.Categories.AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = $"%{query.Search.Trim()}%";
            q = q.Where(c => EF.Functions.Like(c.Name, s));
        }

        q = query.SortDir.ToLowerInvariant() == "desc"
            ? q.OrderByDescending(c => c.Name)
            : q.OrderBy(c => c.Name);

        var total = await q.CountAsync(ct);
        var items = await q
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(c => new CategoryReadDto(c.Id, c.Name, c.Description, c.Products.Count))
            .ToListAsync(ct);

        return new PagedResult<CategoryReadDto>
        {
            Items = items, TotalCount = total, Page = query.Page, PageSize = query.PageSize
        };
    }

    public async Task<CategoryReadDto> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var c = await db.Categories.Include(c => c.Products)
            .FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Category {id} was not found.");

        return new CategoryReadDto(c.Id, c.Name, c.Description, c.Products.Count);
    }

    public async Task<CategoryReadDto> CreateAsync(CreateCategoryDto dto, CancellationToken ct = default)
    {
        var category = new Category { Name = dto.Name, Description = dto.Description };
        db.Categories.Add(category);
        await db.SaveChangesAsync(ct);
        return new CategoryReadDto(category.Id, category.Name, category.Description, 0);
    }

    public async Task<CategoryReadDto> UpdateAsync(int id, UpdateCategoryDto dto, CancellationToken ct = default)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Category {id} was not found.");

        category.Name = dto.Name;
        category.Description = dto.Description;
        await db.SaveChangesAsync(ct);
        return await GetByIdAsync(id, ct);
    }

    /// <summary>Soft delete: the row stays in the database, hidden by a query filter.</summary>
    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Category {id} was not found.");

        if (await db.Products.AnyAsync(p => p.CategoryId == id, ct))
            throw new InvalidOperationException($"Category {id} cannot be deleted because it still has products.");

        category.IsDeleted = true;
        category.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<CategoryReadDto> RestoreAsync(int id, CancellationToken ct = default)
    {
        var category = await db.Categories.IgnoreQueryFilters()
            .Include(c => c.Products)
            .FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Category {id} was not found.");

        if (!category.IsDeleted)
            throw new InvalidOperationException($"Category {id} is not deleted.");

        category.IsDeleted = false;
        category.DeletedAt = null;
        await db.SaveChangesAsync(ct);
        return new CategoryReadDto(category.Id, category.Name, category.Description, category.Products.Count);
    }
}
