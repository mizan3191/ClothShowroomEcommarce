using Microsoft.EntityFrameworkCore;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

public class ErrorLogManager : IErrorLogManager
{
    private readonly AppDbContext _db;
    public ErrorLogManager(AppDbContext db) => _db = db;

    public Task<List<ErrorLog>> GetRecentAsync(int take = 300) =>
        _db.ErrorLogs.AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Take(take)
            .ToListAsync();

    public async Task LogAsync(ErrorLog log)
    {
        _db.ErrorLogs.Add(log);
        await _db.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var entity = await _db.ErrorLogs.FindAsync(id);
        if (entity is null) return;
        _db.ErrorLogs.Remove(entity);
        await _db.SaveChangesAsync();
    }

    public Task ClearAsync() => _db.ErrorLogs.ExecuteDeleteAsync();
}
