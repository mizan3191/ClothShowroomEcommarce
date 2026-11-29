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
        var user = await _db.Users
            .SingleOrDefaultAsync(x => x.Username == username && x.IsActive);

        if (user is null) return null;

        var result = _passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        return result == PasswordVerificationResult.Success ? user : null;
    }
}
