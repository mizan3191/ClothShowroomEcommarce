using Microsoft.EntityFrameworkCore;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.DataAccess.Search;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;

namespace ClothShowroom.DataAccess.Managers;

public class ProductManager : IProductManager
{
    private readonly AppDbContext _db;
    private readonly IImageManager _images;
    private readonly ProductCatalogCache _catalog;

    public ProductManager(AppDbContext db, IImageManager images, ProductCatalogCache catalog)
    {
        _db = db;
        _images = images;
        _catalog = catalog;
    }

    private IQueryable<Product> BaseQuery() => _db.Products
        .Include(p => p.Category).ThenInclude(c => c!.ParentCategory)
        .Include(p => p.Variants)
        .Include(p => p.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.DisplayOrder).ThenBy(i => i.Id))
        .AsSplitQuery();

    public async Task<List<Product>> GetStorefrontAsync(string? categorySlug = null, string? search = null, string? sort = null)
    {
        if (!string.IsNullOrWhiteSpace(search))
            return (await SearchStorefrontAsync(search, categorySlug, sort)).Products;

        var q = BaseQuery()
            .AsNoTracking()
            .Where(p => p.IsActive)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(categorySlug))
            q = q.Where(p => p.Category != null && p.Category.IsActive &&
                (p.Category.Slug == categorySlug ||
                 (p.Category.ParentCategory != null && p.Category.ParentCategory.Slug == categorySlug)));

        q = ApplySort(q, sort);

        return await q.ToListAsync();
    }

    /// <summary>
    /// Typo tolerant storefront search. Ranking runs over the cached catalogue,
    /// so live type-ahead suggestions stay fast even while the visitor types.
    /// </summary>
    public async Task<ProductSearchResponse> SearchStorefrontAsync(string? search, string? categorySlug = null, string? sort = null, int take = 0)
    {
        var response = new ProductSearchResponse();
        var term = (search ?? "").Trim();
        if (term.Length == 0) return response;

        response.NormalizedTerm = ProductSearchEngine.Normalize(term);

        var catalog = await _catalog.GetAsync();
        IEnumerable<Product> candidates = catalog;

        if (!string.IsNullOrWhiteSpace(categorySlug))
        {
            candidates = candidates.Where(p => p.Category is not null && p.Category.IsActive &&
                (p.Category.Slug == categorySlug ||
                 (p.Category.ParentCategory is not null && p.Category.ParentCategory.Slug == categorySlug)));
        }

        var hits = ProductSearchEngine.Rank(candidates, term);
        if (hits.Count == 0) return response;

        response.UsedFuzzy = hits.Any(h => h.Fuzzy);
        // No product matched the phrase exactly, but close ones did: offer the best as "did you mean".
        if (!hits.Any(h => h.Exact))
            response.Suggestion = hits[0].Product.Name;

        var ordered = SortHits(hits, sort);
        response.Products = take > 0 ? ordered.Take(take).ToList() : ordered;
        return response;
    }

    public Task<List<Product>> GetFeaturedAsync(int take = 8) =>
        BaseQuery().AsNoTracking()
            .Where(p => p.IsActive && p.IsFeatured)
            .OrderByDescending(p => p.CreatedAt)
            .Take(take)
            .ToListAsync();

    public Task<List<Product>> GetAllAsync() =>
        BaseQuery().AsNoTracking()
            .OrderByDescending(p => p.CreatedAt).ToListAsync();

    public async Task<List<ProductStockRow>> GetStockReportAsync()
    {
        var products = await BaseQuery().AsNoTracking()
            .OrderBy(p => p.Name)
            .ToListAsync();

        var productIds = products.Select(p => p.Id).ToList();
        if (productIds.Count == 0) return new List<ProductStockRow>();

        // Buying side: every purchase line for these products.
        var purchaseItems = await _db.PurchaseItems
            .Where(i => productIds.Contains(i.ProductId))
            .Select(i => new
            {
                i.ProductVariantId,
                i.Quantity,
                i.UnitCost,
                PurchaseDate = i.Purchase!.PurchaseDate
            })
            .ToListAsync();

        var purchaseStats = purchaseItems
            .GroupBy(i => i.ProductVariantId)
            .ToDictionary(
                g => g.Key,
                g => (
                    Qty: g.Sum(i => i.Quantity),
                    Amount: g.Sum(i => i.UnitCost * i.Quantity),
                    LastDate: g.Max(i => i.PurchaseDate)));

        // Fallback when an older stock-in only exists in the movement ledger.
        var purchaseMovements = await _db.StockMovements
            .Where(m => productIds.Contains(m.ProductId) && m.MovementType == StockMovementType.Purchase)
            .Select(m => new
            {
                m.ProductVariantId,
                m.QuantityChange,
                m.UnitAmount,
                m.CreatedAt
            })
            .ToListAsync();

        var movementStats = purchaseMovements
            .GroupBy(m => m.ProductVariantId)
            .ToDictionary(
                g => g.Key,
                g => (
                    Qty: g.Sum(m => m.QuantityChange),
                    Amount: g.Sum(m => m.UnitAmount * m.QuantityChange),
                    LastDate: g.Max(m => m.CreatedAt)));

        // Selling side: actual order lines, cancelled orders excluded.
        var sales = await (
            from i in _db.OrderItems
            join o in _db.Orders on i.OrderId equals o.Id
            where o.Status != OrderStatus.Cancelled
            select new { i.ProductVariantId, i.Quantity, i.UnitPrice })
            .ToListAsync();

        var salesStats = sales
            .GroupBy(i => i.ProductVariantId)
            .ToDictionary(
                g => g.Key,
                g => (
                    Qty: g.Sum(i => i.Quantity),
                    Revenue: g.Sum(i => i.UnitPrice * i.Quantity)));

        var rows = new List<ProductStockRow>(products.Count);

        foreach (var product in products)
        {
            var row = new ProductStockRow
            {
                ProductId = product.Id,
                Name = product.Name,
                ImageUrl = product.ImageUrl,
                Brand = product.Brand,
                Fabric = product.Fabric,
                CategoryId = product.CategoryId,
                ParentCategoryId = product.Category?.ParentCategoryId,
                IsActive = product.IsActive,
                IsFeatured = product.IsFeatured,
                BasePrice = product.BasePrice,
                DiscountPrice = product.DiscountPrice,
                Category = product.Category is null
                    ? "—"
                    : product.Category.ParentCategory is null
                        ? product.Category.Name
                        : $"{product.Category.ParentCategory.Name} · {product.Category.Name}"
            };

            foreach (var variant in product.Variants.OrderBy(v => v.Color).ThenBy(v => v.Size))
            {
                var purchasedQty = 0;
                var purchaseAmount = 0m;
                DateTime? purchasedAt = null;

                if (purchaseStats.TryGetValue(variant.Id, out var purchase))
                {
                    purchasedQty = purchase.Qty;
                    purchaseAmount = purchase.Amount;
                    purchasedAt = purchase.LastDate;
                }
                else if (movementStats.TryGetValue(variant.Id, out var movement))
                {
                    purchasedQty = movement.Qty;
                    purchaseAmount = movement.Amount;
                    purchasedAt = movement.LastDate;
                }

                var soldQty = 0;
                var soldRevenue = 0m;

                if (salesStats.TryGetValue(variant.Id, out var sale))
                {
                    soldQty = sale.Qty;
                    soldRevenue = sale.Revenue;
                }

                row.Variants.Add(new ProductStockVariantRow
                {
                    VariantId = variant.Id,
                    Sku = variant.Sku,
                    Size = variant.Size,
                    Color = variant.Color,
                    Stock = variant.StockQuantity,
                    LowStockThreshold = variant.LowStockThreshold,
                    SellPrice = variant.Price > 0 ? variant.Price : product.EffectivePrice,
                    IsActive = variant.IsActive,
                    PurchasedQty = purchasedQty,
                    PurchaseAmount = purchaseAmount,
                    LastPurchasedAt = purchasedAt,
                    SoldQty = soldQty,
                    SoldRevenue = soldRevenue
                });
            }

            rows.Add(row);
        }

        return rows;
    }

    public Task<Product?> GetAsync(int id) =>
        BaseQuery().AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);

    public Task<Product?> GetBySlugAsync(string slug) =>
        BaseQuery().AsNoTracking()
            .FirstOrDefaultAsync(p => p.Slug == slug && p.IsActive);

    public async Task<(Product? Item, string? Error)> CreateAsync(
        Product product,
        IEnumerable<ProductVariant> variants,
        IEnumerable<ImageUploadRequest>? images = null)
    {
        product.Name = (product.Name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(product.Name)) return (null, "Product name required.");
        if (product.BasePrice < 0) return (null, "Base price invalid.");

        var imageList = images?.ToList() ?? new List<ImageUploadRequest>();
        var validatedImages = new List<(string Mime, string SafeName, byte[] Data, bool IsPrimary)>();
        foreach (var img in imageList)
        {
            var (ok, mime, safeName, err) = ImageManager.Validate(img.FileName, img.ContentType, img.Data);
            if (!ok) return (null, err);
            validatedImages.Add((mime, safeName, img.Data, img.IsPrimary));
        }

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

        ProductImage? primaryImg = null;
        if (validatedImages.Count > 0)
        {
            var hasExplicitPrimary = validatedImages.Any(x => x.IsPrimary);
            for (var i = 0; i < validatedImages.Count; i++)
            {
                var item = validatedImages[i];
                var isPrimary = hasExplicitPrimary ? item.IsPrimary && primaryImg is null : i == 0;
                var stored = new StoredImage
                {
                    FileName = item.SafeName,
                    ContentType = item.Mime,
                    Data = item.Data,
                    Size = item.Data.LongLength,
                    CreatedAt = DateTime.UtcNow
                };
                var pi = new ProductImage
                {
                    StoredImage = stored,
                    IsPrimary = isPrimary,
                    DisplayOrder = i
                };
                if (isPrimary) primaryImg = pi;
                product.Images.Add(pi);
            }
        }

        _db.Products.Add(product);
        await _db.SaveChangesAsync();

        if (primaryImg is not null)
        {
            product.ImageUrl = $"/api/images/{primaryImg.StoredImageId}";
            await _db.SaveChangesAsync();
        }

        _catalog.Invalidate();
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
        entity.SearchKeywords = product.SearchKeywords ?? "";
        entity.BasePrice = product.BasePrice;
        entity.DiscountPrice = product.DiscountPrice;
        entity.ImageUrl = product.ImageUrl ?? "";
        entity.IsFeatured = product.IsFeatured;
        entity.IsActive = product.IsActive;
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        _catalog.Invalidate();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active)
    {
        var entity = await _db.Products.FindAsync(id);
        if (entity is null) return (false, "Product not found.");
        entity.IsActive = active;
        await _db.SaveChangesAsync();
        _catalog.Invalidate();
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
            await _db.SaveChangesAsync();

            if (variant.StockQuantity != 0)
            {
                var prodName = await _db.Products.Where(p => p.Id == variant.ProductId).Select(p => p.Name).FirstOrDefaultAsync() ?? "";
                _db.StockMovements.Add(new StockMovement
                {
                    ProductId = variant.ProductId,
                    ProductVariantId = variant.Id,
                    ProductName = prodName,
                    Sku = variant.Sku,
                    Size = variant.Size,
                    Color = variant.Color,
                    MovementType = Domain.Enums.StockMovementType.Adjustment,
                    QuantityChange = variant.StockQuantity,
                    StockAfter = variant.StockQuantity,
                    UnitAmount = variant.Price,
                    ReferenceNumber = "ADJ",
                    PartyName = "Staff",
                    Note = "New variant initial stock",
                    PerformedBy = "Staff",
                    CreatedAt = DateTime.UtcNow
                });
                await _db.SaveChangesAsync();
            }
        }
        else
        {
            var entity = await _db.ProductVariants.Include(v => v.Product).FirstOrDefaultAsync(v => v.Id == variant.Id);
            if (entity is null) return (false, "Variant not found.");
            if (await _db.ProductVariants.AnyAsync(v => v.Sku == variant.Sku && v.Id != variant.Id))
                return (false, "SKU already exists.");
            var delta = variant.StockQuantity - entity.StockQuantity;
            entity.Sku = variant.Sku;
            entity.Size = variant.Size;
            entity.Color = variant.Color;
            entity.Price = variant.Price;
            entity.StockQuantity = variant.StockQuantity;
            entity.LowStockThreshold = variant.LowStockThreshold;
            entity.IsActive = variant.IsActive;

            if (delta != 0)
            {
                _db.StockMovements.Add(new StockMovement
                {
                    ProductId = entity.ProductId,
                    ProductVariantId = entity.Id,
                    ProductName = entity.Product?.Name ?? "",
                    Sku = entity.Sku,
                    Size = entity.Size,
                    Color = entity.Color,
                    MovementType = Domain.Enums.StockMovementType.Adjustment,
                    QuantityChange = delta,
                    StockAfter = entity.StockQuantity,
                    UnitAmount = entity.Price,
                    ReferenceNumber = "ADJ",
                    PartyName = "Staff",
                    Note = "Manual stock adjustment",
                    PerformedBy = "Staff",
                    CreatedAt = DateTime.UtcNow
                });
            }
            await _db.SaveChangesAsync();
        }

        _catalog.Invalidate();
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
            _catalog.Invalidate();
            return (true, null);
        }
        _db.ProductVariants.Remove(entity);
        await _db.SaveChangesAsync();
        _catalog.Invalidate();
        return (true, null);
    }

    public async Task<(List<ProductImage> Added, string? Error)> AddImagesAsync(int productId, IEnumerable<ImageUploadRequest> images)
    {
        var product = await _db.Products.Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == productId);
        if (product is null) return (new List<ProductImage>(), "Product not found.");

        var requests = images.ToList();
        if (requests.Count == 0) return (new List<ProductImage>(), "No image files selected.");

        var validated = new List<(string Mime, string SafeName, byte[] Data, bool IsPrimary)>();
        foreach (var req in requests)
        {
            var (ok, mime, safeName, err) = ImageManager.Validate(req.FileName, req.ContentType, req.Data);
            if (!ok) return (new List<ProductImage>(), err);
            validated.Add((mime, safeName, req.Data, req.IsPrimary));
        }

        var nextOrder = product.Images.Count == 0 ? 0 : product.Images.Max(i => i.DisplayOrder) + 1;
        var hasPrimary = product.Images.Any(i => i.IsPrimary);
        var added = new List<ProductImage>();

        foreach (var item in validated)
        {
            var makePrimary = item.IsPrimary || !hasPrimary;
            if (makePrimary && hasPrimary)
            {
                foreach (var existing in product.Images) existing.IsPrimary = false;
            }

            var stored = new StoredImage
            {
                FileName = item.SafeName,
                ContentType = item.Mime,
                Data = item.Data,
                Size = item.Data.LongLength,
                CreatedAt = DateTime.UtcNow
            };
            var pi = new ProductImage
            {
                ProductId = productId,
                StoredImage = stored,
                IsPrimary = makePrimary,
                DisplayOrder = nextOrder++
            };
            hasPrimary = hasPrimary || makePrimary;
            product.Images.Add(pi);
            added.Add(pi);
        }

        await _db.SaveChangesAsync();

        var primary = product.Images.FirstOrDefault(i => i.IsPrimary) ?? product.Images.OrderBy(i => i.DisplayOrder).ThenBy(i => i.Id).FirstOrDefault();
        if (primary is not null)
        {
            product.ImageUrl = $"/api/images/{primary.StoredImageId}";
            product.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }

        _catalog.Invalidate();
        return (added, null);
    }

    public async Task<(bool Ok, string? Error)> SetPrimaryImageAsync(int productId, int productImageId)
    {
        var product = await _db.Products.Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == productId);
        if (product is null) return (false, "Product not found.");

        var target = product.Images.FirstOrDefault(i => i.Id == productImageId);
        if (target is null) return (false, "Image not found.");

        foreach (var img in product.Images)
            img.IsPrimary = img.Id == productImageId;

        product.ImageUrl = $"/api/images/{target.StoredImageId}";
        product.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        _catalog.Invalidate();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> DeleteImageAsync(int productId, int productImageId)
    {
        var product = await _db.Products.Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == productId);
        if (product is null) return (false, "Product not found.");

        var target = product.Images.FirstOrDefault(i => i.Id == productImageId);
        if (target is null) return (false, "Image not found.");

        var storedImageId = target.StoredImageId;
        var wasPrimary = target.IsPrimary;

        _db.ProductImages.Remove(target);
        product.Images.Remove(target);

        if (wasPrimary)
        {
            var next = product.Images.OrderBy(i => i.DisplayOrder).ThenBy(i => i.Id).FirstOrDefault();
            if (next is not null)
            {
                next.IsPrimary = true;
                product.ImageUrl = $"/api/images/{next.StoredImageId}";
            }
            else if (product.ImageUrl.StartsWith("/api/images/", StringComparison.OrdinalIgnoreCase))
            {
                product.ImageUrl = "";
            }
        }

        product.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await _images.DeleteIfUnusedAsync(storedImageId);
        _catalog.Invalidate();
        return (true, null);
    }

    private static string MakeSlug(string name) =>
        string.Join('-', name.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static IQueryable<Product> ApplySort(IQueryable<Product> q, string? sort) => sort switch
    {
        "price-asc" => q.OrderBy(p => p.DiscountPrice ?? p.BasePrice),
        "price-desc" => q.OrderByDescending(p => p.DiscountPrice ?? p.BasePrice),
        "name" => q.OrderBy(p => p.Name),
        "newest" => q.OrderByDescending(p => p.CreatedAt),
        _ => q.OrderByDescending(p => p.IsFeatured).ThenByDescending(p => p.CreatedAt)
    };

    private static List<Product> SortHits(List<SearchHit> hits, string? sort)
    {
        var relevance = hits.Select(h => h.Product);
        return sort switch
        {
            "price-asc" => relevance.OrderBy(p => p.EffectivePrice).ToList(),
            "price-desc" => relevance.OrderByDescending(p => p.EffectivePrice).ToList(),
            "name" => relevance.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            "newest" => relevance.OrderByDescending(p => p.CreatedAt).ToList(),
            _ => relevance.ToList()
        };
    }
}
