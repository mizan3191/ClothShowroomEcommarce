using Microsoft.EntityFrameworkCore;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

public class ProductManager : IProductManager
{
    private readonly AppDbContext _db;
    public ProductManager(AppDbContext db) => _db = db;

    public Task<List<Product>> GetStorefrontAsync(string? categorySlug = null, string? search = null, string? sort = null)
    {
        var q = _db.Products
            .Include(p => p.Category).ThenInclude(c => c!.ParentCategory)
            .Include(p => p.Variants)
            .AsNoTracking()
            .Where(p => p.IsActive)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(categorySlug))
            q = q.Where(p => p.Category != null && p.Category.IsActive &&
                (p.Category.Slug == categorySlug ||
                 (p.Category.ParentCategory != null && p.Category.ParentCategory.Slug == categorySlug)));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(p => p.Name.Contains(term) || p.Brand.Contains(term) || p.Fabric.Contains(term));
        }

        q = sort switch
        {
            "price-asc" => q.OrderBy(p => p.DiscountPrice ?? p.BasePrice),
            "price-desc" => q.OrderByDescending(p => p.DiscountPrice ?? p.BasePrice),
            "name" => q.OrderBy(p => p.Name),
            "newest" => q.OrderByDescending(p => p.CreatedAt),
            _ => q.OrderByDescending(p => p.IsFeatured).ThenByDescending(p => p.CreatedAt)
        };

        return q.ToListAsync();
    }

    public Task<List<Product>> GetFeaturedAsync(int take = 8) =>
        _db.Products.Include(p => p.Category).ThenInclude(c => c!.ParentCategory).Include(p => p.Variants).AsNoTracking()
            .Where(p => p.IsActive && p.IsFeatured)
            .OrderByDescending(p => p.CreatedAt)
            .Take(take)
            .ToListAsync();

    public Task<List<Product>> GetAllAsync() =>
        _db.Products.Include(p => p.Category).ThenInclude(c => c!.ParentCategory).Include(p => p.Variants).AsNoTracking()
            .OrderByDescending(p => p.CreatedAt).ToListAsync();

    public Task<Product?> GetAsync(int id) =>
        _db.Products.Include(p => p.Category).ThenInclude(c => c!.ParentCategory).Include(p => p.Variants)
            .AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);

    public Task<Product?> GetBySlugAsync(string slug) =>
        _db.Products.Include(p => p.Category).ThenInclude(c => c!.ParentCategory).Include(p => p.Variants).AsNoTracking()
            .FirstOrDefaultAsync(p => p.Slug == slug && p.IsActive);

    public async Task<(Product? Item, string? Error)> CreateAsync(Product product, IEnumerable<ProductVariant> variants)
    {
        product.Name = (product.Name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(product.Name)) return (null, "Product name required.");
        if (product.BasePrice < 0) return (null, "Base price invalid.");

        var slug = MakeSlug(product.Name);
        if (await _db.Products.AnyAsync(p => p.Slug == slug))
            slug = $"{slug}-{DateTime.UtcNow.Ticks % 100000}";
        product.Slug = slug;
        product.CreatedAt = DateTime.UtcNow;

        foreach (var v in variants)
        {
            v.ProductId = 0;
            if (string.IsNullOrWhiteSpace(v.Sku)) v.Sku = $"{slug}-{v.Size}-{v.Color}".Trim('-').ToUpperInvariant();
            if (v.Price <= 0) v.Price = product.DiscountPrice ?? product.BasePrice;
            if (v.StockQuantity < 0) v.StockQuantity = 0;
            product.Variants.Add(v);
        }

        _db.Products.Add(product);
        await _db.SaveChangesAsync();
        return (product, null);
    }

    public async Task<(bool Ok, string? Error)> UpdateAsync(Product product)
    {
        var entity = await _db.Products.FindAsync(product.Id);
        if (entity is null) return (false, "Product not found.");
        entity.Name = (product.Name ?? "").Trim();
        entity.CategoryId = product.CategoryId;
        entity.Description = product.Description ?? "";
        entity.Brand = product.Brand ?? "";
        entity.Fabric = product.Fabric ?? "";
        entity.BasePrice = product.BasePrice;
        entity.DiscountPrice = product.DiscountPrice;
        entity.ImageUrl = product.ImageUrl ?? "";
        entity.IsFeatured = product.IsFeatured;
        entity.IsActive = product.IsActive;
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active)
    {
        var entity = await _db.Products.FindAsync(id);
        if (entity is null) return (false, "Product not found.");
        entity.IsActive = active;
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> UpsertVariantAsync(ProductVariant variant)
    {
        if (variant.ProductId <= 0) return (false, "Product is required.");
        if (string.IsNullOrWhiteSpace(variant.Sku)) return (false, "SKU required.");
        if (variant.Price <= 0) return (false, "Variant price must be greater than zero.");

        if (variant.Id == 0)
        {
            if (await _db.ProductVariants.AnyAsync(v => v.Sku == variant.Sku))
                return (false, "SKU already exists.");
            _db.ProductVariants.Add(variant);
        }
        else
        {
            var entity = await _db.ProductVariants.FindAsync(variant.Id);
            if (entity is null) return (false, "Variant not found.");
            if (await _db.ProductVariants.AnyAsync(v => v.Sku == variant.Sku && v.Id != variant.Id))
                return (false, "SKU already exists.");
            entity.Sku = variant.Sku;
            entity.Size = variant.Size;
            entity.Color = variant.Color;
            entity.Price = variant.Price;
            entity.StockQuantity = variant.StockQuantity;
            entity.LowStockThreshold = variant.LowStockThreshold;
            entity.IsActive = variant.IsActive;
        }

        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> DeleteVariantAsync(int variantId)
    {
        var entity = await _db.ProductVariants.FindAsync(variantId);
        if (entity is null) return (false, "Variant not found.");
        if (await _db.OrderItems.AnyAsync(i => i.ProductVariantId == variantId))
        {
            entity.IsActive = false;
            await _db.SaveChangesAsync();
            return (true, null);
        }
        _db.ProductVariants.Remove(entity);
        await _db.SaveChangesAsync();
        return (true, null);
    }

    private static string MakeSlug(string name) =>
        string.Join('-', name.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
