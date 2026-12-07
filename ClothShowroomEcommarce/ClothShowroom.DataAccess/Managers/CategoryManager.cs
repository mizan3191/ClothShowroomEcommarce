using Microsoft.EntityFrameworkCore;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

public class CategoryManager : ICategoryManager
{
    private readonly AppDbContext _db;
    private readonly IImageManager _images;

    public CategoryManager(AppDbContext db, IImageManager images)
    {
        _db = db;
        _images = images;
    }

    public Task<List<Category>> GetAllAsync(bool activeOnly = false)
    {
        var q = _db.Categories
            .Include(c => c.Products)
            .Include(c => c.Children).ThenInclude(ch => ch.Products)
            .AsNoTracking()
            .AsSplitQuery()
            .AsQueryable();

        if (activeOnly) q = q.Where(c => c.IsActive);

        return q.OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name).ToListAsync();
    }

    public Task<Category?> GetAsync(int id) =>
        _db.Categories
            .Include(c => c.Products)
            .Include(c => c.Children).ThenInclude(ch => ch.Products)
            .AsNoTracking()
            .AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == id);

    public async Task<(Category? Item, string? Error)> CreateAsync(Category category, ImageUploadRequest? uploadedImage = null)
    {
        category.Name = (category.Name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(category.Name)) return (null, "Category name required.");

        if (category.ParentCategoryId is not null)
        {
            var parent = await _db.Categories.FindAsync(category.ParentCategoryId);
            if (parent is null) return (null, "Parent category not found.");
            if (parent.ParentCategoryId is not null)
                return (null, "Subcategories can only be created under a top-level category.");
            if (uploadedImage is null && string.IsNullOrWhiteSpace(category.ImageUrl))
            {
                category.ImageUrl = parent.ImageUrl;
                category.StoredImageId = parent.StoredImageId;
            }
        }

        if (uploadedImage is not null)
        {
            var (saved, imgErr) = await _images.SaveAsync(uploadedImage.FileName, uploadedImage.ContentType, uploadedImage.Data);
            if (saved is null) return (null, imgErr);
            category.StoredImageId = saved.Id;
            category.ImageUrl = $"/api/images/{saved.Id}";
        }

        category.Slug = MakeSlug(category.Name);
        if (await _db.Categories.AnyAsync(c => c.Slug == category.Slug))
            category.Slug = $"{category.Slug}-{DateTime.UtcNow.Ticks % 10000}";
        _db.Categories.Add(category);
        await _db.SaveChangesAsync();
        return (category, null);
    }

    public async Task<(bool Ok, string? Error)> UpdateAsync(Category category, ImageUploadRequest? uploadedImage = null, bool clearUploadedImage = false)
    {
        var entity = await _db.Categories
            .Include(c => c.Children)
            .FirstOrDefaultAsync(c => c.Id == category.Id);
        if (entity is null) return (false, "Category not found.");

        if (category.ParentCategoryId == entity.Id)
            return (false, "A category cannot be its own parent.");

        if (category.ParentCategoryId is not null)
        {
            if (entity.Children.Count > 0)
                return (false, "This category has subcategories. Move them out before making it a subcategory.");

            var parent = await _db.Categories.FindAsync(category.ParentCategoryId);
            if (parent is null) return (false, "Parent category not found.");
            if (parent.ParentCategoryId is not null)
                return (false, "Only one level of subcategories is supported.");
        }

        entity.Name = (category.Name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(entity.Name)) return (false, "Category name required.");

        var oldStoredImageId = entity.StoredImageId;

        if (uploadedImage is not null)
        {
            var (saved, imgErr) = await _images.SaveAsync(uploadedImage.FileName, uploadedImage.ContentType, uploadedImage.Data);
            if (saved is null) return (false, imgErr);
            entity.StoredImageId = saved.Id;
            entity.ImageUrl = $"/api/images/{saved.Id}";
        }
        else if (clearUploadedImage)
        {
            entity.StoredImageId = null;
            entity.ImageUrl = category.ImageUrl ?? "";
        }
        else
        {
            entity.ImageUrl = category.ImageUrl ?? "";
            if (entity.StoredImageId is not null && !entity.ImageUrl.Equals($"/api/images/{entity.StoredImageId}", StringComparison.OrdinalIgnoreCase))
                entity.StoredImageId = null;
        }

        entity.Description = category.Description ?? "";
        entity.DisplayOrder = category.DisplayOrder;
        entity.IsActive = category.IsActive;
        entity.ParentCategoryId = category.ParentCategoryId;
        await _db.SaveChangesAsync();

        if (oldStoredImageId is not null && oldStoredImageId != entity.StoredImageId)
            await _images.DeleteIfUnusedAsync(oldStoredImageId.Value);

        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active)
    {
        var entity = await _db.Categories.FindAsync(id);
        if (entity is null) return (false, "Category not found.");
        entity.IsActive = active;
        await _db.SaveChangesAsync();
        return (true, null);
    }

    private static string MakeSlug(string name)
    {
        var lower = name.ToLowerInvariant().Replace("'", "").Replace("&", "and");
        var chars = lower.Select(ch => char.IsLetterOrDigit(ch) ? ch : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Trim('-');
    }
}
