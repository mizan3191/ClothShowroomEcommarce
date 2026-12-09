using Microsoft.EntityFrameworkCore;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

public class SupplierManager : ISupplierManager
{
    private readonly AppDbContext _db;
    public SupplierManager(AppDbContext db) => _db = db;

    public Task<List<Supplier>> GetAllAsync(bool activeOnly = false, string? search = null)
    {
        var q = _db.Suppliers.AsNoTracking().AsQueryable();
        if (activeOnly) q = q.Where(s => s.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(s => s.Name.Contains(term) || s.CompanyName.Contains(term) || s.Phone.Contains(term));
        }
        return q.OrderBy(s => s.Name).ToListAsync();
    }

    public async Task<List<SupplierSummaryDto>> GetSummariesAsync(string? search = null)
    {
        var q = _db.Suppliers
            .Include(s => s.Purchases).ThenInclude(p => p.Items)
            .Include(s => s.Purchases).ThenInclude(p => p.Payments)
            .AsNoTracking()
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(s => s.Name.Contains(term) || s.CompanyName.Contains(term) || s.Phone.Contains(term));
        }

        var list = await q.OrderBy(s => s.Name).ToListAsync();
        return list.Select(s => new SupplierSummaryDto
        {
            Supplier = s,
            PurchaseCount = s.Purchases.Count,
            TotalUnits = s.Purchases.Sum(p => p.Items.Sum(i => i.Quantity)),
            TotalPurchased = s.Purchases.Sum(p => p.TotalAmount),
            TotalPaid = s.Purchases.Sum(p => p.Payments.Sum(pay => pay.Amount)),
            LastPurchaseDate = s.Purchases.Count > 0 ? s.Purchases.Max(p => p.PurchaseDate) : null
        }).ToList();
    }

    public Task<Supplier?> GetAsync(int id) =>
        _db.Suppliers
            .Include(s => s.Purchases).ThenInclude(p => p.Items)
            .Include(s => s.Purchases).ThenInclude(p => p.Payments)
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id);

    public async Task<(Supplier? Item, string? Error)> CreateAsync(Supplier supplier)
    {
        supplier.Name = (supplier.Name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(supplier.Name))
            return (null, "Supplier name is required.");

        supplier.CompanyName = (supplier.CompanyName ?? "").Trim();
        supplier.Phone = (supplier.Phone ?? "").Trim();
        supplier.Email = (supplier.Email ?? "").Trim();
        supplier.Address = (supplier.Address ?? "").Trim();
        supplier.Notes = (supplier.Notes ?? "").Trim();
        supplier.CreatedAt = DateTime.UtcNow;

        _db.Suppliers.Add(supplier);
        await _db.SaveChangesAsync();
        return (supplier, null);
    }

    public async Task<(bool Ok, string? Error)> UpdateAsync(Supplier supplier)
    {
        var entity = await _db.Suppliers.FindAsync(supplier.Id);
        if (entity is null) return (false, "Supplier not found.");

        var name = (supplier.Name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(name)) return (false, "Supplier name is required.");

        entity.Name = name;
        entity.CompanyName = (supplier.CompanyName ?? "").Trim();
        entity.Phone = (supplier.Phone ?? "").Trim();
        entity.Email = (supplier.Email ?? "").Trim();
        entity.Address = (supplier.Address ?? "").Trim();
        entity.Notes = (supplier.Notes ?? "").Trim();
        entity.IsActive = supplier.IsActive;

        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active)
    {
        var entity = await _db.Suppliers.FindAsync(id);
        if (entity is null) return (false, "Supplier not found.");
        entity.IsActive = active;
        await _db.SaveChangesAsync();
        return (true, null);
    }
}
