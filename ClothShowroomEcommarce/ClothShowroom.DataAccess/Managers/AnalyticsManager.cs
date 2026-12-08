using Microsoft.EntityFrameworkCore;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Enums;

namespace ClothShowroom.DataAccess.Managers;

/// <summary>
/// Read side of the customer behaviour store: searches, carts, locations and
/// area demand. Capture happens in the web layer through StorefrontAnalytics.
/// </summary>
public class AnalyticsManager : IAnalyticsManager
{
    private static readonly TimeSpan AbandonAfter = TimeSpan.FromHours(6);

    private readonly AppDbContext _db;
    public AnalyticsManager(AppDbContext db) => _db = db;

    public async Task<CustomerInsights> GetInsightsAsync()
    {
        var now = DateTime.UtcNow;
        var weekAgo = now.AddDays(-7);
        var abandonCutoff = now - AbandonAfter;

        var searches = await _db.SearchLogs.AsNoTracking()
            .OrderByDescending(s => s.CreatedAt)
            .Take(3000)
            .ToListAsync();

        var visitors = await _db.VisitorSessions.AsNoTracking()
            .OrderByDescending(v => v.LastSeenAt)
            .Take(3000)
            .ToListAsync();

        var carts = await _db.CartSnapshots.AsNoTracking()
            .Include(c => c.Items)
            .AsSplitQuery()
            .OrderByDescending(c => c.UpdatedAt)
            .Take(3000)
            .ToListAsync();

        var orders = await _db.Orders.AsNoTracking()
            .Include(o => o.Items)
            .OrderByDescending(o => o.CreatedAt)
            .Take(5000)
            .ToListAsync();

        var abandoned = carts
            .Where(c => c.Status == CartSnapshotStatus.Active && c.UpdatedAt < abandonCutoff)
            .ToList();

        var converted = carts.Count(c => c.Status == CartSnapshotStatus.Converted);
        var cleared = carts.Count(c => c.Status == CartSnapshotStatus.Cleared);
        var active = carts
            .Where(c => c.Status == CartSnapshotStatus.Active && c.UpdatedAt >= abandonCutoff)
            .ToList();

        var funnel = converted + cleared + abandoned.Count;
        var conversionRate = funnel == 0 ? 0 : Math.Round((double)converted / funnel * 100, 1);

        var visitorGroups = visitors
            .GroupBy(v => AreaKey(v.City, v.Area), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        var areaDemand = orders
            .GroupBy(o => AreaKey(o.City, o.Area), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                visitorGroups.TryGetValue(g.Key, out var areaVisitors);
                var latest = g.OrderByDescending(o => o.CreatedAt).First();
                var orderPoint = g.FirstOrDefault(o => o.Latitude is not null);
                var visitorPoint = areaVisitors?.FirstOrDefault(v => v.Latitude is not null);
                return new AreaDemandDto
                {
                    Area = g.Key,
                    Orders = g.Count(),
                    Revenue = g.Sum(o => o.TotalAmount),
                    Customers = g.Select(o => o.CustomerId).Distinct().Count(),
                    Visitors = areaVisitors?.Count ?? 0,
                    Latitude = orderPoint?.Latitude ?? visitorPoint?.Latitude,
                    Longitude = orderPoint?.Longitude ?? visitorPoint?.Longitude,
                    LastOrderAt = latest?.CreatedAt
                };
            })
            .OrderByDescending(a => a.Revenue)
            .ThenByDescending(a => a.Orders)
            .Take(15)
            .ToList();

        var mostAdded = carts
            .SelectMany(c => c.Items)
            .GroupBy(i => i.ProductName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new CartProductStatDto
            {
                ProductName = g.Key,
                Carts = g.Select(i => i.CartSnapshotId).Distinct().Count(),
                Quantity = g.Sum(i => i.Quantity),
                Value = g.Sum(i => i.LineTotal)
            })
            .OrderByDescending(x => x.Quantity)
            .ThenByDescending(x => x.Carts)
            .Take(10)
            .ToList();

        var orderedProducts = orders
            .SelectMany(o => o.Items)
            .GroupBy(i => i.ProductName.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new TopProductDto
            {
                Name = g.Key,
                Quantity = g.Sum(i => i.Quantity),
                Revenue = g.Sum(i => i.LineTotal)
            })
            .OrderByDescending(x => x.Quantity)
            .ThenByDescending(x => x.Revenue)
            .Take(10)
            .ToList();

        var locatedOrders = orders
            .Where(o => o.Latitude is not null && o.Longitude is not null)
            .Take(12)
            .Select(o => new LocationOrderDto
            {
                OrderId = o.Id,
                OrderNumber = o.OrderNumber,
                CustomerName = o.ContactName,
                City = o.City,
                Area = o.Area,
                Latitude = o.Latitude,
                Longitude = o.Longitude,
                TotalAmount = o.TotalAmount,
                CreatedAt = o.CreatedAt
            })
            .ToList();

        return new CustomerInsights
        {
            TotalVisitors = await _db.VisitorSessions.CountAsync(),
            VisitorsLast7Days = await _db.VisitorSessions.CountAsync(v => v.LastSeenAt >= weekAgo),
            VisitorsWithGps = await _db.VisitorSessions.CountAsync(v => v.Latitude != null && v.Longitude != null),
            TotalSearches = await _db.SearchLogs.CountAsync(),
            SearchesLast7Days = await _db.SearchLogs.CountAsync(s => s.CreatedAt >= weekAgo),
            DistinctSearchTerms = await _db.SearchLogs.Select(s => s.NormalizedTerm).Distinct().CountAsync(),
            ZeroResultSearches = await _db.SearchLogs.CountAsync(s => s.ResultCount == 0),
            FuzzySearches = await _db.SearchLogs.CountAsync(s => s.WasFuzzy),

            ActiveCarts = active.Count,
            ActiveCartValue = active.Sum(c => c.TotalAmount),
            AbandonedCarts = abandoned.Count,
            AbandonedCartValue = abandoned.Sum(c => c.TotalAmount),
            ConvertedCarts = converted,
            ClearedCarts = cleared,
            CartConversionRate = conversionRate,

            TotalOrders = orders.Count,
            OrdersWithLocation = orders.Count(o => o.Latitude is not null && o.Longitude is not null),
            AreasReached = areaDemand.Count,

            TopSearchTerms = searches
                .Where(s => !string.IsNullOrWhiteSpace(s.NormalizedTerm))
                .GroupBy(s => s.NormalizedTerm, StringComparer.OrdinalIgnoreCase)
                .Select(g => new SearchTermStatDto
                {
                    Term = g.OrderByDescending(s => s.CreatedAt).First().Term,
                    Count = g.Count(),
                    ZeroResults = g.Count(s => s.ResultCount == 0),
                    AverageResults = Math.Round(g.Average(s => s.ResultCount), 1),
                    LastSearchedAt = g.Max(s => s.CreatedAt)
                })
                .OrderByDescending(x => x.Count)
                .ThenByDescending(x => x.LastSearchedAt)
                .Take(12)
                .ToList(),

            RecentSearches = searches.Take(15).Select(ToSearchDto).ToList(),

            ZeroResultTerms = searches
                .Where(s => s.ResultCount == 0)
                .GroupBy(s => s.NormalizedTerm, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderByDescending(s => s.CreatedAt).First())
                .OrderByDescending(s => s.CreatedAt)
                .Take(12)
                .Select(ToSearchDto)
                .ToList(),

            AbandonedCartList = abandoned.Take(15).Select(c => new CartSnapshotDto
            {
                Id = c.Id,
                VisitorKey = c.VisitorKey,
                CustomerName = c.CustomerName,
                CustomerPhone = c.CustomerPhone,
                City = c.City,
                Area = c.Area,
                Status = "Active",
                LineCount = c.Items.Count,
                TotalQuantity = c.TotalQuantity,
                TotalAmount = c.TotalAmount,
                CreatedAt = c.CreatedAt,
                UpdatedAt = c.UpdatedAt,
                Items = c.Items.Select(i => new CartSnapshotItemDto
                {
                    ProductName = i.ProductName,
                    Options = i.Options,
                    ImageUrl = i.ImageUrl,
                    UnitPrice = i.UnitPrice,
                    Quantity = i.Quantity,
                    LineTotal = i.LineTotal
                }).ToList()
            }).ToList(),

            MostAddedProducts = mostAdded,
            TopOrderedProducts = orderedProducts,
            AreaDemand = areaDemand,
            VisitorPoints = visitors
                .Where(v => v.Latitude is not null && v.Longitude is not null)
                .Take(20)
                .Select(v => new VisitorPointDto
                {
                    VisitorKey = v.VisitorKey,
                    City = v.City,
                    Area = v.Area,
                    IpAddress = v.IpAddress,
                    GeoSource = v.GeoSource,
                    Latitude = v.Latitude,
                    Longitude = v.Longitude,
                    VisitCount = v.VisitCount,
                    LastSeenAt = v.LastSeenAt
                })
                .ToList(),

            RecentLocatedOrders = locatedOrders
        };
    }

    private static SearchLogDto ToSearchDto(Domain.Entities.SearchLog s) => new()
    {
        Term = s.Term,
        MatchedTerm = s.MatchedTerm,
        WasFuzzy = s.WasFuzzy,
        CategorySlug = s.CategorySlug,
        ResultCount = s.ResultCount,
        City = s.City,
        Area = s.Area,
        VisitorKey = s.VisitorKey,
        CreatedAt = s.CreatedAt
    };

    private static string AreaKey(string? city, string? area)
    {
        if (!string.IsNullOrWhiteSpace(city)) return city.Trim();
        if (!string.IsNullOrWhiteSpace(area)) return area.Trim();
        return "Unknown";
    }
}
