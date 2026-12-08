using ClothShowroom.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ClothShowroom.DataAccess.Search;

/// <summary>
/// Short lived catalogue snapshot used by storefront search and type-ahead.
/// The catalogue is tiny compared to a query per keystroke, and every product
/// mutation invalidates the snapshot so the owner still sees edits immediately.
/// </summary>
public sealed class ProductCatalogCache
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(20);

    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private IReadOnlyList<Product>? _items;
    private DateTime _loadedAtUtc;

    public ProductCatalogCache(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    public void Invalidate() => _items = null;

    public async Task<IReadOnlyList<Product>> GetAsync(CancellationToken cancellationToken = default)
    {
        var snapshot = _items;
        if (snapshot is not null && DateTime.UtcNow - _loadedAtUtc < Lifetime)
            return snapshot;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            snapshot = _items;
            if (snapshot is not null && DateTime.UtcNow - _loadedAtUtc < Lifetime)
                return snapshot;

            await using var db = await _factory.CreateDbContextAsync(cancellationToken);
            var products = await db.Products
                .AsNoTracking()
                .Where(p => p.IsActive)
                .Include(p => p.Category).ThenInclude(c => c!.ParentCategory)
                .Include(p => p.Variants)
                .Include(p => p.Images.OrderByDescending(i => i.IsPrimary).ThenBy(i => i.DisplayOrder).ThenBy(i => i.Id))
                .AsSplitQuery()
                .ToListAsync(cancellationToken);

            _items = products;
            _loadedAtUtc = DateTime.UtcNow;
            return products;
        }
        finally
        {
            _gate.Release();
        }
    }
}
