using Microsoft.EntityFrameworkCore;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Widgets;

namespace ClothShowroom.DataAccess.Managers;

/// <summary>
/// Manages per-user dashboard widget assignments. Mirrors the Diagnostic
/// Management System dashboard manager (assign, verify, remove, reorder, reset).
/// </summary>
public class WidgetManager : IWidgetManager
{
    private readonly AppDbContext _db;
    public WidgetManager(AppDbContext db) => _db = db;

    public Task<List<Widget>> GetUserWidgetsAsync(int userId) =>
        _db.Widgets.AsNoTracking()
            .Where(w => w.UserId == userId)
            .OrderBy(w => w.WidgetOrder)
            .ThenBy(w => w.Id)
            .ToListAsync();

    public Task<bool> IsAssignedAsync(int userId, WidgetComponents component) =>
        _db.Widgets.AsNoTracking()
            .AnyAsync(w => w.UserId == userId && w.WidgetComponentId == component);

    public async Task<(Widget? Widget, string? Error)> AssignAsync(Widget widget)
    {
        if (widget.UserId <= 0) return (null, "Please select a user first.");
        if (!await _db.Users.AnyAsync(u => u.Id == widget.UserId)) return (null, "Selected user was not found.");

        if (await IsAssignedAsync(widget.UserId, widget.WidgetComponentId))
            return (null, "Widget is already assigned to this user.");

        int maxOrder = await _db.Widgets
            .Where(w => w.UserId == widget.UserId)
            .Select(w => (int?)w.WidgetOrder)
            .MaxAsync() ?? 0;

        widget.WidgetOrder = maxOrder + 1;
        _db.Widgets.Add(widget);
        await _db.SaveChangesAsync();
        return (widget, null);
    }

    public async Task<bool> RemoveAsync(int id)
    {
        var entity = await _db.Widgets.FirstOrDefaultAsync(w => w.Id == id);
        if (entity is null) return false;

        int userId = entity.UserId;
        _db.Widgets.Remove(entity);
        await _db.SaveChangesAsync();
        await NormalizeOrderAsync(userId);
        return true;
    }

    public async Task<bool> MoveAsync(int id, int userId, string direction)
    {
        var items = await _db.Widgets
            .Where(w => w.UserId == userId)
            .OrderBy(w => w.WidgetOrder)
            .ThenBy(w => w.Id)
            .ToListAsync();

        int idx = items.FindIndex(w => w.Id == id);
        if (idx < 0) return false;

        bool moveUp = string.Equals(direction, "up", StringComparison.OrdinalIgnoreCase);
        int swapIdx = moveUp ? idx - 1 : idx + 1;
        if (swapIdx < 0 || swapIdx >= items.Count) return false;

        (items[idx], items[swapIdx]) = (items[swapIdx], items[idx]);
        for (int i = 0; i < items.Count; i++)
            items[i].WidgetOrder = i + 1;

        await _db.SaveChangesAsync();
        return true;
    }

    public async Task ResetUserWidgetsAsync(int userId, string roleName)
    {
        var existing = await _db.Widgets.Where(w => w.UserId == userId).ToListAsync();
        if (existing.Count > 0) _db.Widgets.RemoveRange(existing);

        int order = 1;
        foreach (var (component, type) in WidgetExtensions.GetRoleDefaults(roleName))
        {
            _db.Widgets.Add(new Widget
            {
                UserId = userId,
                WidgetComponentId = component,
                WidgetType = type,
                WidgetOrder = order++
            });
        }

        await _db.SaveChangesAsync();
    }

    private async Task NormalizeOrderAsync(int userId)
    {
        var items = await _db.Widgets
            .Where(w => w.UserId == userId)
            .OrderBy(w => w.WidgetOrder)
            .ThenBy(w => w.Id)
            .ToListAsync();

        for (int i = 0; i < items.Count; i++)
            items[i].WidgetOrder = i + 1;

        await _db.SaveChangesAsync();
    }
}
