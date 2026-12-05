using StoreManager.Application.Common;

namespace StoreManager.Application.DTOs;

public record AuditLogReadDto(
    int Id,
    string EntityName,
    int EntityId,
    string Action,
    string UserEmail,
    DateTime CreatedAt,
    string? OldValues,
    string? NewValues);

public class AuditLogQuery : PagedQuery
{
    public string? EntityName { get; set; }
    public string? Action { get; set; }
}
