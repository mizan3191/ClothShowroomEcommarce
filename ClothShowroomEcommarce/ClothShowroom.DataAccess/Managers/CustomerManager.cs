using Microsoft.EntityFrameworkCore;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

public class CustomerManager : ICustomerManager
{
    private readonly AppDbContext _db;
    public CustomerManager(AppDbContext db) => _db = db;

    public Task<Customer?> GetAsync(int id) =>
        _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);

    public Task<Customer?> FindByPhoneAsync(string phone) =>
        _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Phone == phone);

    public Task<List<Customer>> GetAllAsync(string? search = null)
    {
        var q = _db.Customers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(c => c.FullName.Contains(term) || c.Phone.Contains(term) || c.Email.Contains(term));
        }
        return q.OrderByDescending(c => c.CreatedAt).ToListAsync();
    }

    public async Task<(Customer? Item, string? Error)> CreateAsync(Customer customer)
    {
        customer.FullName = (customer.FullName ?? "").Trim();
        customer.Phone = (customer.Phone ?? "").Trim();
        if (string.IsNullOrWhiteSpace(customer.FullName)) return (null, "Customer name required.");
        if (string.IsNullOrWhiteSpace(customer.Phone)) return (null, "Phone number required.");
        if (await _db.Customers.AnyAsync(c => c.Phone == customer.Phone))
            return (null, "A customer with this phone already exists.");
        customer.CreatedAt = DateTime.UtcNow;
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();
        return (customer, null);
    }

    public async Task<(bool Ok, string? Error)> UpdateAsync(Customer customer)
    {
        var entity = await _db.Customers.FindAsync(customer.Id);
        if (entity is null) return (false, "Customer not found.");
        entity.FullName = (customer.FullName ?? "").Trim();
        entity.Phone = (customer.Phone ?? "").Trim();
        entity.Email = customer.Email ?? "";
        entity.Address = customer.Address ?? "";
        entity.City = customer.City ?? "";
        entity.Notes = customer.Notes ?? "";
        await _db.SaveChangesAsync();
        return (true, null);
    }
}
