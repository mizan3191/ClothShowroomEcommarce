using Microsoft.EntityFrameworkCore;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Enums;

namespace ClothShowroom.DataAccess.Managers;

public class DashboardManager : IDashboardManager
{
    private readonly AppDbContext _db;
    public DashboardManager(AppDbContext db) => _db = db;

    public async Task<DashboardSummary> GetSummaryAsync(string? username = null)
    {
        var today = DateTime.UtcNow.Date;
        var tomorrow = today.AddDays(1);
        var weekAgo = today.AddDays(-6);
        var staff = (username ?? "").Trim();

        var orders = await _db.Orders
            .Include(o => o.Customer)
            .Include(o => o.Items)
            .Include(o => o.Payments)
            .AsNoTracking()
            .ToListAsync();

        var payments = await _db.Payments.AsNoTracking().ToListAsync();
        var variants = await _db.ProductVariants.Include(v => v.Product).AsNoTracking()
            .Where(v => v.IsActive).ToListAsync();

        var lowStock = variants
            .Where(v => v.StockQuantity <= v.LowStockThreshold)
            .OrderBy(v => v.StockQuantity)
            .Select(v => new LowStockDto
            {
                VariantId = v.Id,
                ProductName = v.Product?.Name ?? "",
                Sku = v.Sku,
                Options = $"{v.Size} / {v.Color}".Trim(' ', '/'),
                StockQuantity = v.StockQuantity,
                LowStockThreshold = v.LowStockThreshold
            }).ToList();

        var topProducts = orders
            .SelectMany(o => o.Items)
            .GroupBy(i => i.ProductName)
            .Select(g => new TopProductDto
            {
                Name = g.Key,
                Quantity = g.Sum(i => i.Quantity),
                Revenue = g.Sum(i => i.LineTotal)
            })
            .OrderByDescending(x => x.Revenue)
            .Take(5)
            .ToList();

        var revenueLast7 = Enumerable.Range(0, 7)
            .Select(i => today.AddDays(-6 + i))
            .Select(day => new RevenuePointDto
            {
                Day = day,
                Revenue = payments.Where(p => p.PaidAt.Date == day).Sum(p => p.Amount),
                Orders = orders.Count(o => o.CreatedAt.Date == day)
            })
            .ToList();

        return new DashboardSummary
        {
            TodayOrders = orders.Count(o => o.CreatedAt >= today && o.CreatedAt < tomorrow),
            TodayRevenue = payments.Where(p => p.PaidAt >= today && p.PaidAt < tomorrow).Sum(p => p.Amount),
            TotalOrders = orders.Count,
            TotalRevenue = payments.Sum(p => p.Amount),
            TotalCustomers = await _db.Customers.CountAsync(),
            TotalProducts = await _db.Products.CountAsync(p => p.IsActive),
            LowStockCount = lowStock.Count,
            PendingOrders = orders.Count(o => o.Status is OrderStatus.Pending or OrderStatus.Confirmed or OrderStatus.Packed),
            OnlineOrders = orders.Count(o => o.Channel == OrderChannel.Online),
            CounterOrders = orders.Count(o => o.Channel == OrderChannel.Counter),
            RecentOrders = orders.OrderByDescending(o => o.CreatedAt).Take(6).ToList(),
            TopProducts = topProducts,
            LowStock = lowStock.Take(6).ToList(),
            RevenueLast7 = revenueLast7,
            MyTodayOrders = staff.Length == 0 ? 0 : orders.Count(o =>
                o.CreatedAt >= today && o.CreatedAt < tomorrow &&
                string.Equals(o.HandledBy, staff, StringComparison.OrdinalIgnoreCase)),
            MyTodayCollected = staff.Length == 0 ? 0 : payments
                .Where(p => p.PaidAt >= today && p.PaidAt < tomorrow &&
                            string.Equals(p.CollectedBy, staff, StringComparison.OrdinalIgnoreCase))
                .Sum(p => p.Amount)
        };
    }
}
