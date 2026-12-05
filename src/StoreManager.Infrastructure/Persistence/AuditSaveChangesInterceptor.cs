using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using StoreManager.Domain.Entities;

namespace StoreManager.Infrastructure.Persistence;

/// <summary>
/// Records an AuditLog row for every create/update/delete of a business
/// entity (Product, Category, Customer, Order, OrderItem). Audit data is
/// captured before the save (old/new values) and written after the save
/// completes, so the recorded EntityId is the real database id.
/// </summary>
public class AuditSaveChangesInterceptor(IHttpContextAccessor httpContextAccessor) : SaveChangesInterceptor
{
    private readonly List<PendingAudit> _pending = new();
    private bool _writingAudit;

    private sealed record PendingAudit(
        object Entity,
        string EntityName,
        string Action,
        string UserEmail,
        string? OldValues,
        string? NewValues);

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken ct = default)
    {
        if (!_writingAudit && eventData.Context is not null)
            Capture(eventData.Context);
        return base.SavingChangesAsync(eventData, result, ct);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken ct = default)
    {
        if (_writingAudit || _pending.Count == 0 || eventData.Context is null)
            return result;

        var pending = _pending.ToList();
        _pending.Clear();

        _writingAudit = true;
        try
        {
            foreach (var p in pending)
            {
                var entityId = GetId(p.Entity);
                eventData.Context.Add(new AuditLog
                {
                    EntityName = p.EntityName,
                    EntityId = entityId,
                    Action = p.Action,
                    UserEmail = p.UserEmail,
                    CreatedAt = DateTime.UtcNow,
                    OldValues = p.OldValues,
                    NewValues = p.NewValues
                });
            }
            await eventData.Context.SaveChangesAsync(ct);
        }
        finally
        {
            _writingAudit = false;
        }

        return result;
    }

    private void Capture(DbContext context)
    {
        var userEmail = httpContextAccessor.HttpContext?.User
            .FindFirst(ClaimTypes.Email)?.Value
            ?? httpContextAccessor.HttpContext?.User
            .FindFirst("email")?.Value
            ?? "system";

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.Entity is not (Product or Category or Customer or Order or OrderItem))
                continue;

            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            var action = entry.State switch
            {
                EntityState.Added => "Created",
                EntityState.Deleted => "Deleted",
                _ => DetectModifiedAction(entry)
            };

            var (oldValues, newValues) = entry.State switch
            {
                EntityState.Added => (null, Serialize(entry.Properties
                    .Where(p => !p.Metadata.IsPrimaryKey())
                    .ToDictionary(p => p.Metadata.Name, p => p.CurrentValue))),
                EntityState.Deleted => (Serialize(entry.Properties
                    .Where(p => !p.Metadata.IsPrimaryKey())
                    .ToDictionary(p => p.Metadata.Name, p => p.OriginalValue)), null),
                _ => (Serialize(entry.Properties
                    .Where(p => p.IsModified && !p.Metadata.IsPrimaryKey())
                    .ToDictionary(p => p.Metadata.Name, p => p.OriginalValue)),
                    Serialize(entry.Properties
                    .Where(p => p.IsModified && !p.Metadata.IsPrimaryKey())
                    .ToDictionary(p => p.Metadata.Name, p => p.CurrentValue)))
            };

            _pending.Add(new PendingAudit(
                entry.Entity,
                entry.Entity.GetType().Name,
                action,
                userEmail,
                oldValues,
                newValues));
        }
    }

    private static string DetectModifiedAction(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry)
    {
        var isDeleted = entry.Properties.FirstOrDefault(p => p.Metadata.Name == "IsDeleted");
        if (isDeleted is not null)
        {
            var was = isDeleted.OriginalValue as bool? ?? false;
            var now = isDeleted.CurrentValue as bool? ?? false;
            if (!was && now) return "SoftDeleted";
            if (was && !now) return "Restored";
        }
        return "Updated";
    }

    private static int GetId(object entity)
    {
        var prop = entity.GetType().GetProperty("Id");
        return prop?.GetValue(entity) is int id ? id : 0;
    }

    private static string? Serialize(Dictionary<string, object?> values)
    {
        if (values.Count == 0)
            return null;
        // Skip RowVersion (binary) — it adds noise to the audit trail.
        values.Remove("RowVersion");
        if (values.Count == 0)
            return null;
        return JsonSerializer.Serialize(values);
    }
}
