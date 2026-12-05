using Microsoft.EntityFrameworkCore;
using StoreManager.Application.Common;
using StoreManager.Application.DTOs;
using StoreManager.Application.Interfaces;
using StoreManager.Domain.Entities;

namespace StoreManager.Application.Services;

public interface INotificationService
{
    /// <summary>Notifications for one user: their own + admin broadcasts (UserId null). Admins see all broadcasts.</summary>
    Task<PagedResult<NotificationReadDto>> ListForUserAsync(int userId, bool isAdmin, PagedQuery query, CancellationToken ct = default);
    Task<int> GetUnreadCountAsync(int userId, bool isAdmin, CancellationToken ct = default);
    Task MarkReadAsync(int userId, bool isAdmin, int notificationId, CancellationToken ct = default);
    Task MarkAllReadAsync(int userId, bool isAdmin, CancellationToken ct = default);

    /// <summary>Writes the notification to the database and pushes it to connected clients.</summary>
    Task<NotificationReadDto> NotifyAdminsAsync(string title, string message, string type, int? relatedOrderId = null, CancellationToken ct = default);
    Task<NotificationReadDto> NotifyUserAsync(int userId, string title, string message, string type, int? relatedOrderId = null, CancellationToken ct = default);
}

public class NotificationService(IAppDbContext db, INotificationPublisher? publisher = null) : INotificationService
{
    public async Task<PagedResult<NotificationReadDto>> ListForUserAsync(int userId, bool isAdmin, PagedQuery query, CancellationToken ct = default)
    {
        var q = db.Notifications.AsQueryable();

        // A user sees their own notifications; admins additionally see the
        // broadcasts (UserId null). Customers never see other users' rows.
        q = isAdmin
            ? q.Where(n => n.UserId == null || n.UserId == userId)
            : q.Where(n => n.UserId == userId);

        q = q.OrderByDescending(n => n.CreatedAt);

        var total = await q.CountAsync(ct);
        var items = await q
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(n => ToDto(n))
            .ToListAsync(ct);

        return new PagedResult<NotificationReadDto>
        {
            Items = items, TotalCount = total, Page = query.Page, PageSize = query.PageSize
        };
    }

    public async Task<int> GetUnreadCountAsync(int userId, bool isAdmin, CancellationToken ct = default)
    {
        var q = db.Notifications.Where(n => !n.IsRead);
        q = isAdmin
            ? q.Where(n => n.UserId == null || n.UserId == userId)
            : q.Where(n => n.UserId == userId);
        return await q.CountAsync(ct);
    }

    public async Task MarkReadAsync(int userId, bool isAdmin, int notificationId, CancellationToken ct = default)
    {
        var notification = await FindVisibleAsync(userId, isAdmin, notificationId, ct)
            ?? throw new KeyNotFoundException($"Notification {notificationId} was not found.");

        notification.IsRead = true;
        await db.SaveChangesAsync(ct);
    }

    public async Task MarkAllReadAsync(int userId, bool isAdmin, CancellationToken ct = default)
    {
        var q = db.Notifications.Where(n => !n.IsRead);
        q = isAdmin
            ? q.Where(n => n.UserId == null || n.UserId == userId)
            : q.Where(n => n.UserId == userId);

        // Load + save (no bulk update here: the Application layer references
        // only core EF Core, and ExecuteUpdate lives in the relational package).
        var unread = await q.ToListAsync(ct);
        foreach (var n in unread)
            n.IsRead = true;
        await db.SaveChangesAsync(ct);
    }

    public async Task<NotificationReadDto> NotifyAdminsAsync(string title, string message, string type, int? relatedOrderId = null, CancellationToken ct = default)
    {
        var notification = new Notification
        {
            UserId = null, // broadcast to all admins
            Title = title,
            Message = message,
            Type = type,
            RelatedOrderId = relatedOrderId
        };
        db.Notifications.Add(notification);
        await db.SaveChangesAsync(ct);

        if (publisher is not null)
            await publisher.PublishToAdminsAsync(title, message, relatedOrderId, ct);

        return ToDto(notification);
    }

    public async Task<NotificationReadDto> NotifyUserAsync(int userId, string title, string message, string type, int? relatedOrderId = null, CancellationToken ct = default)
    {
        var notification = new Notification
        {
            UserId = userId,
            Title = title,
            Message = message,
            Type = type,
            RelatedOrderId = relatedOrderId
        };
        db.Notifications.Add(notification);
        await db.SaveChangesAsync(ct);

        if (publisher is not null)
            await publisher.PublishToUserAsync(userId, title, message, relatedOrderId, ct);

        return ToDto(notification);
    }

    private async Task<Notification?> FindVisibleAsync(int userId, bool isAdmin, int id, CancellationToken ct)
    {
        var q = db.Notifications.Where(n => n.Id == id);
        q = isAdmin
            ? q.Where(n => n.UserId == null || n.UserId == userId)
            : q.Where(n => n.UserId == userId);
        return await q.FirstOrDefaultAsync(ct);
    }

    private static NotificationReadDto ToDto(Notification n) => new(
        n.Id, n.Title, n.Message, n.Type, n.IsRead, n.CreatedAt, n.RelatedOrderId);
}
