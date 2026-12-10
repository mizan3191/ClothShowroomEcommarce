using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

/// <summary>
/// Storefront customer registration and username/password sign-in.
/// Accounts are kept separate from staff users and never grant workspace access.
/// </summary>
public class CustomerAccountManager : ICustomerAccountManager
{
    private readonly AppDbContext _db;
    private readonly IPasswordHasher<CustomerAccount> _passwordHasher;

    public CustomerAccountManager(AppDbContext db, IPasswordHasher<CustomerAccount> passwordHasher)
    {
        _db = db;
        _passwordHasher = passwordHasher;
    }

    public async Task<(Customer? Customer, string? Error)> RegisterAsync(
        string fullName, string username, string password, string phone, string email)
    {
        fullName = (fullName ?? "").Trim();
        username = (username ?? "").Trim().ToLowerInvariant();
        phone = (phone ?? "").Trim();
        email = (email ?? "").Trim();

        if (string.IsNullOrWhiteSpace(fullName)) return (null, "Full name is required.");
        if (fullName.Length > 200) return (null, "Full name is too long.");
        if (string.IsNullOrWhiteSpace(username)) return (null, "Username is required.");
        if (username.Length < 3) return (null, "Username must be at least 3 characters.");
        if (username.Length > 40) return (null, "Username must be 40 characters or fewer.");
        if (!username.All(ch => char.IsLetterOrDigit(ch) || ch is '_' or '.' or '-'))
            return (null, "Username can only contain letters, numbers, dot, dash or underscore.");
        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
            return (null, "Password must be at least 6 characters.");
        if (string.IsNullOrWhiteSpace(phone)) return (null, "Phone number is required.");
        if (phone.Length > 40) return (null, "Phone number is too long.");
        if (email.Length > 200) return (null, "Email is too long.");

        if (await _db.CustomerAccounts.AnyAsync(a => a.Username == username))
            return (null, "This username is already taken.");

        var customer = await _db.Customers.FirstOrDefaultAsync(c => c.Phone == phone);
        if (customer is not null)
        {
            var existingAccount = await _db.CustomerAccounts.AnyAsync(a => a.CustomerId == customer.Id);
            if (existingAccount)
                return (null, "An account already exists for this phone number. Please sign in.");
        }
        else
        {
            customer = new Customer
            {
                FullName = fullName,
                Phone = phone,
                Email = email,
                CreatedAt = DateTime.UtcNow
            };
            _db.Customers.Add(customer);
        }

        if (string.IsNullOrWhiteSpace(customer.FullName)) customer.FullName = fullName;
        if (string.IsNullOrWhiteSpace(customer.Email)) customer.Email = email;

        var account = new CustomerAccount
        {
            Customer = customer,
            Username = username,
            CreatedAt = DateTime.UtcNow
        };
        account.PasswordHash = _passwordHasher.HashPassword(account, password);

        _db.CustomerAccounts.Add(account);
        await _db.SaveChangesAsync();
        return (customer, null);
    }

    public async Task<Customer?> AuthenticateAsync(string username, string password)
    {
        username = (username ?? "").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password)) return null;

        var account = await _db.CustomerAccounts
            .Include(a => a.Customer)
            .FirstOrDefaultAsync(a => a.Username == username);

        if (account is null || !account.IsActive || account.Customer is null || !account.Customer.IsActive)
            return null;

        var result = _passwordHasher.VerifyHashedPassword(account, account.PasswordHash, password);
        if (result == PasswordVerificationResult.Failed) return null;

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
            account.PasswordHash = _passwordHasher.HashPassword(account, password);

        account.LastLoginAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return account.Customer;
    }

    public Task<Customer?> GetCustomerAsync(int customerId) =>
        _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == customerId);
}
