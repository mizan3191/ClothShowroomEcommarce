using ClothShowroom.DataAccess;
using ClothShowroom.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ClothShowroom.DataAccess.Managers;

public record NotificationItem(
    int Id, string Kind, string Title, string Message, string Url, bool IsRead, DateTime CreatedAt);

public interface INotificationManager
{
    event Action? Changed;
    Task AddForStaffAsync(string kind, string title, string message, string url, int? orderId = null, int? chatConversationId = null);
    Task AddForCustomerAsync(int customerId, string kind, string title, string message, string url, int? orderId = null, int? chatConversationId = null);
    Task AddForVisitorAsync(string visitorKey, string kind, string title, string message, string url, int? chatConversationId = null);
    Task<List<NotificationItem>> GetStaffAsync(int take = 20);
    Task<List<NotificationItem>> GetCustomerAsync(int customerId, int take = 20);
    Task<List<NotificationItem>> GetVisitorAsync(string visitorKey, int take = 20);
    Task<int> CountUnreadStaffAsync();
    Task<int> CountUnreadCustomerAsync(int customerId);
    Task<int> CountUnreadVisitorAsync(string visitorKey);
    Task MarkReadAsync(int id);
    Task MarkAllStaffReadAsync();
    Task MarkAllCustomerReadAsync(int customerId);
    Task MarkAllVisitorReadAsync(string visitorKey);
}

/// <summary>
/// In-app notifications for staff (new orders/messages) and customers/visitors
/// (replies, order status changes). Uses DbContextFactory so it can be singleton.
/// </summary>
public class NotificationManager : INotificationManager
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    public NotificationManager(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    public event Action? Changed;
    private void Notify() => Changed?.Invoke();

    public async Task AddForStaffAsync(string kind, string title, string message, string url, int? orderId = null, int? chatConversationId = null)
    {
        await using var db = await _factory.CreateDbContextAsync();
        db.Notifications.Add(new AppNotification
        {
            RecipientType = "Staff",
            Kind = kind,
            Title = title,
            Message = Trim(message, 500),
            Url = url ?? "",
            OrderId = orderId,
            ChatConversationId = chatConversationId,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        Notify();
    }

    public async Task AddForCustomerAsync(int customerId, string kind, string title, string message, string url, int? orderId = null, int? chatConversationId = null)
    {
        if (customerId <= 0) return;
        await using var db = await _factory.CreateDbContextAsync();
        db.Notifications.Add(new AppNotification
        {
            RecipientType = "Customer",
            CustomerId = customerId,
            Kind = kind,
            Title = title,
            Message = Trim(message, 500),
            Url = url ?? "",
            OrderId = orderId,
            ChatConversationId = chatConversationId,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        Notify();
    }

    public async Task AddForVisitorAsync(string visitorKey, string kind, string title, string message, string url, int? chatConversationId = null)
    {
        if (string.IsNullOrWhiteSpace(visitorKey)) return;
        await using var db = await _factory.CreateDbContextAsync();
        db.Notifications.Add(new AppNotification
        {
            RecipientType = "Visitor",
            VisitorKey = visitorKey,
            Kind = kind,
            Title = title,
            Message = Trim(message, 500),
            Url = url ?? "",
            ChatConversationId = chatConversationId,
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        Notify();
    }

    public async Task<List<NotificationItem>> GetStaffAsync(int take = 20)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Notifications.AsNoTracking()
            .Where(n => n.RecipientType == "Staff")
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Take(take)
            .Select(n => new NotificationItem(n.Id, n.Kind, n.Title, n.Message, n.Url, n.IsRead, n.CreatedAt))
            .ToListAsync();
    }

    public async Task<List<NotificationItem>> GetCustomerAsync(int customerId, int take = 20)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Notifications.AsNoTracking()
            .Where(n => n.RecipientType == "Customer" && n.CustomerId == customerId)
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Take(take)
            .Select(n => new NotificationItem(n.Id, n.Kind, n.Title, n.Message, n.Url, n.IsRead, n.CreatedAt))
            .ToListAsync();
    }

    public async Task<List<NotificationItem>> GetVisitorAsync(string visitorKey, int take = 20)
    {
        if (string.IsNullOrWhiteSpace(visitorKey)) return new();
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Notifications.AsNoTracking()
            .Where(n => n.RecipientType == "Visitor" && n.VisitorKey == visitorKey)
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Take(take)
            .Select(n => new NotificationItem(n.Id, n.Kind, n.Title, n.Message, n.Url, n.IsRead, n.CreatedAt))
            .ToListAsync();
    }

    public async Task<int> CountUnreadStaffAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Notifications.CountAsync(n => n.RecipientType == "Staff" && !n.IsRead);
    }

    public async Task<int> CountUnreadCustomerAsync(int customerId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Notifications.CountAsync(n => n.RecipientType == "Customer" && n.CustomerId == customerId && !n.IsRead);
    }

    public async Task<int> CountUnreadVisitorAsync(string visitorKey)
    {
        if (string.IsNullOrWhiteSpace(visitorKey)) return 0;
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Notifications.CountAsync(n => n.RecipientType == "Visitor" && n.VisitorKey == visitorKey && !n.IsRead);
    }

    public async Task MarkReadAsync(int id)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var updated = await db.Notifications.Where(n => n.Id == id && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
        if (updated > 0) Notify();
    }

    public async Task MarkAllStaffReadAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var updated = await db.Notifications.Where(n => n.RecipientType == "Staff" && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
        if (updated > 0) Notify();
    }

    public async Task MarkAllCustomerReadAsync(int customerId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var updated = await db.Notifications.Where(n => n.RecipientType == "Customer" && n.CustomerId == customerId && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
        if (updated > 0) Notify();
    }

    public async Task MarkAllVisitorReadAsync(string visitorKey)
    {
        if (string.IsNullOrWhiteSpace(visitorKey)) return;
        await using var db = await _factory.CreateDbContextAsync();
        var updated = await db.Notifications.Where(n => n.RecipientType == "Visitor" && n.VisitorKey == visitorKey && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
        if (updated > 0) Notify();
    }

    private static string Trim(string? value, int max)
    {
        value ??= "";
        return value.Length <= max ? value : value[..max];
    }
}
