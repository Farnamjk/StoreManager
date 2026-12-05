namespace StoreManager.Application.Interfaces;

/// <summary>
/// Publishes notifications to connected clients in real time (SignalR).
/// Implemented in the Api layer; services only depend on this abstraction.
/// </summary>
public interface INotificationPublisher
{
    Task PublishToAdminsAsync(string title, string message, int? relatedOrderId = null, CancellationToken ct = default);
    Task PublishToUserAsync(int userId, string title, string message, int? relatedOrderId = null, CancellationToken ct = default);
}
