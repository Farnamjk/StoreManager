using Microsoft.AspNetCore.SignalR;
using StoreManager.Api.Hubs;
using StoreManager.Application.Interfaces;

namespace StoreManager.Api.Notifications;

/// <summary>
/// Sends notifications to connected SignalR clients: admins get the
/// "Admins" group broadcast, individual users get their "user-{id}" group.
/// </summary>
public sealed class SignalRNotificationPublisher(IHubContext<NotificationsHub> hub) : INotificationPublisher
{
    public Task PublishToAdminsAsync(string title, string message, int? relatedOrderId = null, CancellationToken ct = default)
        => hub.Clients.Group("Admins").SendAsync("notifications/received", new
        {
            title,
            message,
            type = "Admin",
            relatedOrderId,
            receivedAt = DateTime.UtcNow
        }, ct);

    public Task PublishToUserAsync(int userId, string title, string message, int? relatedOrderId = null, CancellationToken ct = default)
        => hub.Clients.Group($"user-{userId}").SendAsync("notifications/received", new
        {
            title,
            message,
            type = "User",
            relatedOrderId,
            receivedAt = DateTime.UtcNow
        }, ct);
}
