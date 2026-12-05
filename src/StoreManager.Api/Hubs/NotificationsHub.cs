using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace StoreManager.Api.Hubs;

/// <summary>
/// Real-time notifications. Admins join the "Admins" group and receive
/// order/payment events; every signed-in user joins their own
/// "user-{id}" group. Clients call <c>notifications/received</c> when a
/// notification arrives. Requires a JWT (pass the access token in the
/// query string as <c>?access_token=...</c> — standard for SignalR).
/// </summary>
[Authorize]
public class NotificationsHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        if (userId is not null)
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user-{userId}");

        if (Context.User?.IsInRole("Admin") == true)
            await Groups.AddToGroupAsync(Context.ConnectionId, "Admins");

        await base.OnConnectedAsync();
    }

    /// <summary>Used by the client to confirm the connection is live.</summary>
    public Task<string> Ping() => Task.FromResult("pong");
}
