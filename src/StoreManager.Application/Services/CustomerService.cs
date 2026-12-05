using Microsoft.EntityFrameworkCore;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.Services;

public interface ICustomerService
{
    Task<PagedResult<CustomerReadDto>> ListAsync(PagedQuery query, CancellationToken ct = default);
    Task<CustomerReadDto> GetByIdAsync(int id, CancellationToken ct = default);
    Task<CustomerReadDto> CreateAsync(CreateCustomerDto dto, CancellationToken ct = default);
    Task<CustomerReadDto> UpdateAsync(int id, UpdateCustomerDto dto, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);
    Task<CustomerReadDto> RestoreAsync(int id, CancellationToken ct = default);
}

public class CustomerService(IAppDbContext db) : ICustomerService
{
    public async Task<PagedResult<CustomerReadDto>> ListAsync(PagedQuery query, CancellationToken ct = default)
    {
        var q = db.Customers.AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = $"%{query.Search.Trim()}%";
            q = q.Where(c => EF.Functions.Like(c.FullName, s) || EF.Functions.Like(c.Email, s));
        }

        q = query.SortDir.ToLowerInvariant() == "desc"
            ? q.OrderByDescending(c => c.FullName)
            : q.OrderBy(c => c.FullName);

        var total = await q.CountAsync(ct);
        var items = await q
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(c => new CustomerReadDto(c.Id, c.FullName, c.Email, c.Phone, c.CreatedAt))
            .ToListAsync(ct);

        return new PagedResult<CustomerReadDto>
        {
            Items = items, TotalCount = total, Page = query.Page, PageSize = query.PageSize
        };
    }

    public async Task<CustomerReadDto> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var c = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Customer {id} was not found.");

        return new CustomerReadDto(c.Id, c.FullName, c.Email, c.Phone, c.CreatedAt);
    }

    public async Task<CustomerReadDto> CreateAsync(CreateCustomerDto dto, CancellationToken ct = default)
    {
        if (await db.Customers.AnyAsync(c => c.Email == dto.Email, ct))
            throw new InvalidOperationException($"A customer with email '{dto.Email}' already exists.");

        var customer = new Customer { FullName = dto.FullName, Email = dto.Email, Phone = dto.Phone };
        db.Customers.Add(customer);
        await db.SaveChangesAsync(ct);
        return new CustomerReadDto(customer.Id, customer.FullName, customer.Email, customer.Phone, customer.CreatedAt);
    }

    public async Task<CustomerReadDto> UpdateAsync(int id, UpdateCustomerDto dto, CancellationToken ct = default)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Customer {id} was not found.");

        if (await db.Customers.AnyAsync(c => c.Email == dto.Email && c.Id != id, ct))
            throw new InvalidOperationException($"A customer with email '{dto.Email}' already exists.");

        customer.FullName = dto.FullName;
        customer.Email = dto.Email;
        customer.Phone = dto.Phone;
        await db.SaveChangesAsync(ct);
        return await GetByIdAsync(id, ct);
    }

    /// <summary>Soft delete: the row stays in the database, hidden by a query filter.</summary>
    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Customer {id} was not found.");

        if (await db.Orders.AnyAsync(o => o.CustomerId == id, ct))
            throw new InvalidOperationException($"Customer {id} cannot be deleted because they have orders.");

        customer.IsDeleted = true;
        customer.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<CustomerReadDto> RestoreAsync(int id, CancellationToken ct = default)
    {
        var customer = await db.Customers.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new KeyNotFoundException($"Customer {id} was not found.");

        if (!customer.IsDeleted)
            throw new InvalidOperationException($"Customer {id} is not deleted.");

        customer.IsDeleted = false;
        customer.DeletedAt = null;
        await db.SaveChangesAsync(ct);
        return new CustomerReadDto(customer.Id, customer.FullName, customer.Email, customer.Phone, customer.CreatedAt);
    }
}
