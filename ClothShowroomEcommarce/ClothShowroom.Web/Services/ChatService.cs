using ClothShowroom.DataAccess;
using ClothShowroom.DataAccess.Managers;
using ClothShowroom.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ClothShowroom.Web.Services;

/// <summary>
/// Database-backed live chat between storefront visitors and showroom staff.
/// Registered as a singleton and creates a short-lived DbContext per operation so
/// multiple Blazor circuits never share an EF context.
/// </summary>
public class ChatService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly INotificationManager _notifications;

    public ChatService(IDbContextFactory<AppDbContext> factory, INotificationManager notifications)
    {
        _factory = factory;
        _notifications = notifications;
    }

    /// <summary>Raised after a conversation changed. Parameter is the conversation id.</summary>
    public event Action<int>? Changed;

    public async Task<List<ChatConversation>> GetConversationsAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.ChatConversations
            .Include(c => c.Messages)
            .AsNoTracking()
            .AsSplitQuery()
            .OrderByDescending(c => c.LastMessageAt)
            .ToListAsync();
    }

    public async Task<ChatConversation?> GetConversationAsync(int id)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.ChatConversations
            .Include(c => c.Messages)
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public async Task<ChatConversation?> GetVisitorConversationAsync(string visitorKey)
    {
        if (string.IsNullOrWhiteSpace(visitorKey)) return null;
        await using var db = await _factory.CreateDbContextAsync();
        return await db.ChatConversations
            .Include(c => c.Messages)
            .AsNoTracking()
            .AsSplitQuery()
            .Where(c => c.VisitorKey == visitorKey && !c.IsClosed)
            .OrderByDescending(c => c.LastMessageAt)
            .FirstOrDefaultAsync();
    }

    public async Task<List<ChatMessage>> GetMessagesAsync(int conversationId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.ChatMessages
            .AsNoTracking()
            .Where(m => m.ChatConversationId == conversationId)
            .OrderBy(m => m.Id)
            .ToListAsync();
    }

    public async Task<ChatMessage?> SendCustomerMessageAsync(string visitorKey, string? customerName, string body, int? customerId = null)
    {
        body = (body ?? "").Trim();
        if (string.IsNullOrWhiteSpace(visitorKey) || string.IsNullOrWhiteSpace(body)) return null;

        await using var db = await _factory.CreateDbContextAsync();
        var now = DateTime.UtcNow;
        var convo = await db.ChatConversations
            .Where(c => c.VisitorKey == visitorKey && !c.IsClosed)
            .OrderByDescending(c => c.LastMessageAt)
            .FirstOrDefaultAsync();

        if (convo is null)
        {
            convo = new ChatConversation
            {
                VisitorKey = visitorKey,
                CustomerId = customerId,
                CustomerName = string.IsNullOrWhiteSpace(customerName) ? "Guest" : customerName.Trim(),
                CreatedAt = now,
                LastMessageAt = now
            };
            db.ChatConversations.Add(convo);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(customerName)) convo.CustomerName = customerName.Trim();
            if (customerId is > 0) convo.CustomerId = customerId;
        }

        var message = new ChatMessage
        {
            Conversation = convo,
            FromStaff = false,
            AuthorName = convo.CustomerName,
            Body = body,
            CreatedAt = now
        };
        db.ChatMessages.Add(message);
        convo.LastMessageAt = now;
        convo.StaffUnread += 1;

        await db.SaveChangesAsync();
        Notify(convo.Id);

        // Notify staff about new customer chat message.
        var preview = body.Length > 80 ? body[..80] + "..." : body;
        await _notifications.AddForStaffAsync(
            kind: "chat",
            title: $"New message from {convo.CustomerName}",
            message: preview,
            url: $"/admin/chat?conversationId={convo.Id}",
            chatConversationId: convo.Id);

        return message;
    }

    public async Task<ChatMessage?> SendStaffMessageAsync(int conversationId, string authorName, string body)
    {
        body = (body ?? "").Trim();
        if (string.IsNullOrWhiteSpace(body)) return null;

        await using var db = await _factory.CreateDbContextAsync();
        var convo = await db.ChatConversations.FirstOrDefaultAsync(c => c.Id == conversationId);
        if (convo is null) return null;

        var now = DateTime.UtcNow;
        var message = new ChatMessage
        {
            ChatConversationId = convo.Id,
            FromStaff = true,
            AuthorName = string.IsNullOrWhiteSpace(authorName) ? "Showroom team" : authorName.Trim(),
            Body = body,
            CreatedAt = now
        };
        db.ChatMessages.Add(message);
        convo.LastMessageAt = now;
        convo.CustomerUnread += 1;

        await db.SaveChangesAsync();
        Notify(convo.Id);

        // Notify the customer/visitor about staff reply.
        var preview = body.Length > 80 ? body[..80] + "..." : body;
        if (convo.CustomerId is int cid && cid > 0)
        {
            await _notifications.AddForCustomerAsync(
                customerId: cid,
                kind: "chat-reply",
                title: "Reply from Clothique",
                message: preview,
                url: "/account?tab=notifications",
                chatConversationId: convo.Id);
        }
        else if (!string.IsNullOrWhiteSpace(convo.VisitorKey))
        {
            await _notifications.AddForVisitorAsync(
                visitorKey: convo.VisitorKey,
                kind: "chat-reply",
                title: "Reply from Clothique",
                message: preview,
                url: "/?chat=open",
                chatConversationId: convo.Id);
        }

        return message;
    }

    public async Task MarkStaffReadAsync(int conversationId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var updated = await db.ChatConversations
            .Where(c => c.Id == conversationId && c.StaffUnread > 0)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.StaffUnread, 0));
        if (updated > 0) Notify(conversationId);
    }

    public async Task MarkCustomerReadAsync(int conversationId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var updated = await db.ChatConversations
            .Where(c => c.Id == conversationId && c.CustomerUnread > 0)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.CustomerUnread, 0));
        if (updated > 0) Notify(conversationId);
    }

    public async Task<int> GetStaffUnreadAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.ChatConversations.SumAsync(c => c.StaffUnread);
    }

    private void Notify(int conversationId) => Changed?.Invoke(conversationId);
}
