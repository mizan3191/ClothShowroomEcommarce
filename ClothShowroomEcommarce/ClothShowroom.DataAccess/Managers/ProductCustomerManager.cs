using Microsoft.EntityFrameworkCore;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

public class ProductManager : IProductManager
{
    private readonly AppDbContext _db;
    public ProductManager(AppDbContext db) => _db = db;

    public Task<List<Product>> GetAllAsync() =>
        _db.Products.Include(p => p.Variants).AsNoTracking().Where(p => p.IsActive).ToListAsync();

    public Task<Product?> GetAsync(int id) =>
        _db.Products.Include(p => p.Variants).AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);

    public async Task<(Product? Item, string? Error)> CreateAsync(Product product)
    {
        product.Name = product.Name.Trim();
        if (string.IsNullOrWhiteSpace(product.Name)) return (null, "Name required.");
        if (product.BasePrice < 0) return (null, "Price invalid.");
        var slug = product.Name.ToLowerInvariant().Replace(' ', '-');
        if (await _db.Products.AnyAsync(p => p.Slug == slug)) return (null, "Duplicate product.");
        product.Slug = slug;
        _db.Products.Add(product);
        await _db.SaveChangesAsync();
        return (product, null);
    }
}

public class CustomerManager : ICustomerManager
{
    private readonly AppDbContext _db;
    public CustomerManager(AppDbContext db) => _db = db;

    public Task<Customer?> GetAsync(int id) => _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
    public Task<List<Customer>> GetAllAsync() => _db.Customers.AsNoTracking().OrderBy(c => c.FullName).ToListAsync();

    public async Task<(Customer? Item, string? Error)> CreateAsync(Customer customer)
    {
        customer.FullName = customer.FullName.Trim();
        if (string.IsNullOrWhiteSpace(customer.FullName)) return (null, "Name required.");
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();
        return (customer, null);
    }
}
