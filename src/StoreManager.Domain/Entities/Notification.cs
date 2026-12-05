namespace StoreManager.Domain.Entities;

/// <summary>
/// An in-app notification. UserId null means "all admins" (broadcast);
/// otherwise the notification belongs to one user.
/// </summary>
public class Notification
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Type { get; set; } = "Info"; // Info | OrderCreated | OrderStatus | Payment | Stock
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int? RelatedOrderId { get; set; }
}
