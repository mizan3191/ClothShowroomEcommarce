using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

public class UserManager : IUserManager
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<AppUser> _passwordHasher;

    public UserManager(AppDbContext db, IPasswordHasher<AppUser> passwordHasher)
    {
        _db = db;
        _passwordHasher = passwordHasher;
    }

    public async Task<AppUser?> AuthenticateAsync(string username, string password)
    {
        username = (username ?? "").Trim();
        var user = await _db.Users.SingleOrDefaultAsync(x => x.Username == username && x.IsActive);
        if (user is null) return null;

        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed) return null;

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = _passwordHasher.HashPassword(user, password);

        user.LastLoginAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return user;
    }

    public Task<List<AppUser>> GetAllAsync() =>
        _db.Users.AsNoTracking().OrderBy(u => u.FullName).ToListAsync();

    public Task<AppUser?> GetAsync(int id) =>
        _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);

    public async Task<(AppUser? User, string? Error)> CreateAsync(AppUser user, string password)
    {
        user.Username = (user.Username ?? "").Trim();
        user.FullName = (user.FullName ?? "").Trim();
        if (string.IsNullOrWhiteSpace(user.Username)) return (null, "Username required.");
        if (string.IsNullOrWhiteSpace(user.FullName)) return (null, "Full name required.");
        if (string.IsNullOrWhiteSpace(password) || password.Length < 6) return (null, "Password must be at least 6 characters.");
        if (await _db.Users.AnyAsync(u => u.Username == user.Username)) return (null, "Username already exists.");

        user.PasswordHash = _passwordHasher.HashPassword(user, password);
        user.AllowedPages = user.Role == "Admin" ? "*" : (user.AllowedPages ?? "");
        user.IsActive = true;
        user.CreatedAt = DateTime.UtcNow;
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return (user, null);
    }

    public async Task<(bool Ok, string? Error)> UpdateAsync(AppUser user)
    {
        var entity = await _db.Users.FindAsync(user.Id);
        if (entity is null) return (false, "User not found.");
        entity.FullName = (user.FullName ?? "").Trim();
        entity.Email = user.Email ?? "";
        entity.Phone = user.Phone ?? "";
        entity.Role = user.Role ?? "";
        entity.AllowedPages = user.Role == "Admin" ? "*" : (user.AllowedPages ?? "");
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active)
    {
        var user = await _db.Users.FindAsync(id);
        if (user is null) return (false, "User not found.");
        user.IsActive = active;
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> ResetPasswordAsync(int id, string newPassword)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            return (false, "Password must be at least 6 characters.");
        var user = await _db.Users.FindAsync(id);
        if (user is null) return (false, "User not found.");
        user.PasswordHash = _passwordHasher.HashPassword(user, newPassword);
        await _db.SaveChangesAsync();
        return (true, null);
    }
}
