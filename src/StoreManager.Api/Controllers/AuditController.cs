using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StoreManager.Application.DTOs;
using StoreManager.Application.Services;

namespace StoreManager.Api.Controllers;

/// <summary>Read-only audit trail: who changed what, when. Admin only.</summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Route("api/[controller]")]
[Authorize(Policy = "AdminOnly")]
public class AuditController(IAuditService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? entityName = null,
        [FromQuery] string? action = null,
        CancellationToken ct = default)
        => Ok(await service.ListAsync(new AuditLogQuery
        {
            Page = page, PageSize = pageSize, EntityName = entityName, Action = action
        }, ct));
}
