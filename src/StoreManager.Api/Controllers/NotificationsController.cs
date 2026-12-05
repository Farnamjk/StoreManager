using System.IdentityModel.Tokens.Jwt;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Services;

namespace StoreManager.Api.Controllers;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Route("api/[controller]")]
[Authorize]
public class NotificationsController(INotificationService service) : ControllerBase
{
    private int CurrentUserId()
    {
        // NOTE: the JWT handler maps the "sub" claim to NameIdentifier by
        // default, so look for both names.
        var sub = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(sub, out var id) ? id : 0;
    }

    private bool IsAdmin() => User.IsInRole("Admin");

    [HttpGet]
    public async Task<ActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
        => Ok(await service.ListForUserAsync(CurrentUserId(), IsAdmin(),
            new PagedQuery { Page = page, PageSize = pageSize }, ct));

    [HttpGet("unread-count")]
    public async Task<ActionResult> UnreadCount(CancellationToken ct)
        => Ok(new { unreadCount = await service.GetUnreadCountAsync(CurrentUserId(), IsAdmin(), ct) });

    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkRead(int id, CancellationToken ct)
    {
        await service.MarkReadAsync(CurrentUserId(), IsAdmin(), id, ct);
        return NoContent();
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        await service.MarkAllReadAsync(CurrentUserId(), IsAdmin(), ct);
        return NoContent();
    }
}
