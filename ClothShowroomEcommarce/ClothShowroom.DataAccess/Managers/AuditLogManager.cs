using Microsoft.EntityFrameworkCore;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

public class AuditLogManager : IAuditLogManager
{
    private readonly AppDbContext _db;
    public AuditLogManager(AppDbContext db) => _db = db;

    public Task<List<AuditLog>> GetRecentAsync(int take = 300) =>
        _db.AuditLogs.AsNoTracking()
            .OrderByDescending(a => a.Timestamp)
            .Take(take)
            .ToListAsync();

    public async Task DeleteAsync(int id)
    {
        var entity = await _db.AuditLogs.FindAsync(id);
        if (entity is null) return;
        _db.AuditLogs.Remove(entity);
        await _db.SaveChangesAsync();
    }

    public Task ClearAsync() => _db.AuditLogs.ExecuteDeleteAsync();
}
