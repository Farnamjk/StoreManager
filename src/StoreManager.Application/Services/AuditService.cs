using Microsoft.EntityFrameworkCore;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;

namespace StoreManager.Application.Services;

public interface IAuditService
{
    Task<PagedResult<AuditLogReadDto>> ListAsync(AuditLogQuery query, CancellationToken ct = default);
}

public class AuditService(IAppDbContext db) : IAuditService
{
    public async Task<PagedResult<AuditLogReadDto>> ListAsync(AuditLogQuery query, CancellationToken ct = default)
    {
        var q = db.AuditLogs.AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.EntityName))
            q = q.Where(a => a.EntityName == query.EntityName.Trim());

        if (!string.IsNullOrWhiteSpace(query.Action))
            q = q.Where(a => a.Action == query.Action.Trim());

        q = q.OrderByDescending(a => a.CreatedAt);

        var total = await q.CountAsync(ct);
        var items = await q
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(a => new AuditLogReadDto(
                a.Id, a.EntityName, a.EntityId, a.Action, a.UserEmail,
                a.CreatedAt, a.OldValues, a.NewValues))
            .ToListAsync(ct);

        return new PagedResult<AuditLogReadDto>
        {
            Items = items, TotalCount = total, Page = query.Page, PageSize = query.PageSize
        };
    }
}
