namespace StoreManager.Domain.Entities;

/// <summary>
/// One audit record per create/update/delete of a business entity,
/// written by the EF Core save-changes interceptor.
/// </summary>
public class AuditLog
{
    public int Id { get; set; }
    public string EntityName { get; set; } = string.Empty;
    public int EntityId { get; set; }
    public string Action { get; set; } = string.Empty; // Created | Updated | Deleted | SoftDeleted | Restored
    public string UserEmail { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? OldValues { get; set; } // JSON
    public string? NewValues { get; set; } // JSON
}
