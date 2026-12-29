namespace ClothShowroom.Common;

public class PlaceOrderLine
{
    public int VariantId { get; set; }
    public int Quantity { get; set; }
}

public class PlaceOrderRequest
{
    public int? CustomerId { get; set; }
    public string CustomerName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public string City { get; set; } = "";
    public string Area { get; set; } = "";
    public string Note { get; set; } = "";
    public string HandledBy { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string IpAddress { get; set; } = "";
    public string VisitorKey { get; set; } = "";
    public Domain.Enums.OrderChannel Channel { get; set; } = Domain.Enums.OrderChannel.Online;
    public decimal DeliveryCharge { get; set; }
    public decimal Discount { get; set; }
    public Domain.Enums.PaymentMethod PaymentMethod { get; set; } = Domain.Enums.PaymentMethod.Cash;
    public string PaymentSender { get; set; } = "";
    public string PaymentReference { get; set; } = "";
    /// <summary>True when bKash/Nagad is paid through the hosted gateway after the order is created.</summary>
    public bool UsePaymentGateway { get; set; }
    public List<PlaceOrderLine> Lines { get; set; } = new();
}

public class TopProductDto
{
    public string Name { get; set; } = "";
    public int Quantity { get; set; }
    public decimal Revenue { get; set; }
}

public class LowStockDto
{
    public int VariantId { get; set; }
    public string ProductName { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Options { get; set; } = "";
    public int StockQuantity { get; set; }
    public int LowStockThreshold { get; set; }
}

public class RevenuePointDto
{
    public DateTime Day { get; set; }
    public decimal Revenue { get; set; }
    public int Orders { get; set; }
}

public class DashboardSummary
{
    public int TodayOrders { get; set; }
    public decimal TodayRevenue { get; set; }
    public int TotalOrders { get; set; }
    public decimal TotalRevenue { get; set; }
    public int TotalCustomers { get; set; }
    public int TotalProducts { get; set; }
    public int LowStockCount { get; set; }
    public int PendingOrders { get; set; }
    public int OnlineOrders { get; set; }
    public int CounterOrders { get; set; }
    public List<Domain.Entities.Order> RecentOrders { get; set; } = new();
    public List<TopProductDto> TopProducts { get; set; } = new();
    public List<LowStockDto> LowStock { get; set; } = new();
    public List<RevenuePointDto> RevenueLast7 { get; set; } = new();

    /// <summary>Orders handled today by the signed-in staff member (counter sales).</summary>
    public int MyTodayOrders { get; set; }
    /// <summary>Payments collected today by the signed-in staff member.</summary>
    public decimal MyTodayCollected { get; set; }
}

public class ImageUploadRequest
{
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public bool IsPrimary { get; set; }
}

// ── Customer behaviour / analytics ──────────────────────────────────────────

public class SearchTermStatDto
{
    public string Term { get; set; } = "";
    public int Count { get; set; }
    public int ZeroResults { get; set; }
    public double AverageResults { get; set; }
    public DateTime LastSearchedAt { get; set; }
}

public class SearchLogDto
{
    public string Term { get; set; } = "";
    public string MatchedTerm { get; set; } = "";
    public bool WasFuzzy { get; set; }
    public string CategorySlug { get; set; } = "";
    public int ResultCount { get; set; }
    public string City { get; set; } = "";
    public string Area { get; set; } = "";
    public string VisitorKey { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Storefront search output: ranked products, an optional "did you mean"
/// suggestion when nothing matched exactly, and whether fuzzy matching was used.
/// </summary>
public class ProductSearchResponse
{
    public List<Domain.Entities.Product> Products { get; set; } = new();
    public string? Suggestion { get; set; }
    public bool UsedFuzzy { get; set; }
    public string NormalizedTerm { get; set; } = "";
}

public class CartSnapshotItemDto
{
    public string ProductName { get; set; } = "";
    public string Options { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal { get; set; }
}

public class CartSnapshotDto
{
    public int Id { get; set; }
    public string VisitorKey { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerPhone { get; set; } = "";
    public string City { get; set; } = "";
    public string Area { get; set; } = "";
    public string Status { get; set; } = "";
    public int LineCount { get; set; }
    public int TotalQuantity { get; set; }
    public decimal TotalAmount { get; set; }
    public int? OrderId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? ConvertedAt { get; set; }
    public List<CartSnapshotItemDto> Items { get; set; } = new();
    public string ItemSummary => string.Join(", ", Items.Select(i => $"{i.Quantity}× {i.ProductName}"));
}

public class AreaDemandDto
{
    public string Area { get; set; } = "";
    public int Orders { get; set; }
    public decimal Revenue { get; set; }
    public int Customers { get; set; }
    public int Visitors { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public DateTime? LastOrderAt { get; set; }
}

public class VisitorPointDto
{
    public string VisitorKey { get; set; } = "";
    public string City { get; set; } = "";
    public string Area { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string GeoSource { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public int VisitCount { get; set; }
    public DateTime LastSeenAt { get; set; }
}

public class CartProductStatDto
{
    public string ProductName { get; set; } = "";
    public int Carts { get; set; }
    public int Quantity { get; set; }
    public decimal Value { get; set; }
}

public class LocationOrderDto
{
    public int OrderId { get; set; }
    public string OrderNumber { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string City { get; set; } = "";
    public string Area { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public decimal TotalAmount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class CustomerInsights
{
    public int TotalVisitors { get; set; }
    public int VisitorsLast7Days { get; set; }
    public int VisitorsWithGps { get; set; }
    public int TotalSearches { get; set; }
    public int SearchesLast7Days { get; set; }
    public int DistinctSearchTerms { get; set; }
    public int ZeroResultSearches { get; set; }
    public int FuzzySearches { get; set; }

    public int ActiveCarts { get; set; }
    public decimal ActiveCartValue { get; set; }
    public int AbandonedCarts { get; set; }
    public decimal AbandonedCartValue { get; set; }
    public int ConvertedCarts { get; set; }
    public int ClearedCarts { get; set; }
    public double CartConversionRate { get; set; }

    public int TotalOrders { get; set; }
    public int OrdersWithLocation { get; set; }
    public int AreasReached { get; set; }

    public List<SearchTermStatDto> TopSearchTerms { get; set; } = new();
    public List<SearchLogDto> RecentSearches { get; set; } = new();
    public List<SearchLogDto> ZeroResultTerms { get; set; } = new();
    public List<CartSnapshotDto> AbandonedCartList { get; set; } = new();
    public List<CartProductStatDto> MostAddedProducts { get; set; } = new();
    public List<TopProductDto> TopOrderedProducts { get; set; } = new();
    public List<AreaDemandDto> AreaDemand { get; set; } = new();
    public List<VisitorPointDto> VisitorPoints { get; set; } = new();
    public List<LocationOrderDto> RecentLocatedOrders { get; set; } = new();
}

// ── Supplier & Purchase / Stock tracking ────────────────────────────────────

public class PurchaseLineRequest
{
    public int ProductId { get; set; }
    public int? VariantId { get; set; }
    public string Size { get; set; } = "";
    public string Color { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
    /// <summary>Optional selling price when creating a new Size/Color variant on the fly.</summary>
    public decimal? SellingPrice { get; set; }
}

public class CreatePurchaseRequest
{
    public int SupplierId { get; set; }
    public DateTime PurchaseDate { get; set; } = DateTime.UtcNow;
    public string InvoiceNumber { get; set; } = "";
    public decimal Discount { get; set; }
    public decimal OtherCost { get; set; }
    public decimal PaidAmount { get; set; }
    public Domain.Enums.PaymentMethod PaymentMethod { get; set; } = Domain.Enums.PaymentMethod.Cash;
    public string PaymentReference { get; set; } = "";
    public string Note { get; set; } = "";
    public string PurchasedBy { get; set; } = "";
    public List<PurchaseLineRequest> Lines { get; set; } = new();
}

public class SupplierSummaryDto
{
    public Domain.Entities.Supplier Supplier { get; set; } = new();
    public int PurchaseCount { get; set; }
    public int TotalUnits { get; set; }
    public decimal TotalPurchased { get; set; }
    public decimal TotalPaid { get; set; }
    public decimal TotalDue => Math.Max(0, TotalPurchased - TotalPaid);
    public DateTime? LastPurchaseDate { get; set; }
}

/// <summary>One product row in the staff stock &amp; pricing / profit report.</summary>
public class ProductStockRow
{
    public int ProductId { get; set; }
    public string Name { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public string Brand { get; set; } = "";
    public string Fabric { get; set; } = "";
    public string Category { get; set; } = "";
    public int? CategoryId { get; set; }
    public int? ParentCategoryId { get; set; }
    public bool IsActive { get; set; }
    public bool IsFeatured { get; set; }
    public decimal BasePrice { get; set; }
    public decimal? DiscountPrice { get; set; }
    public List<ProductStockVariantRow> Variants { get; set; } = new();

    public int VariantCount => Variants.Count;

    // ── Buying side ────────────────────────────────────────────────
    public int PurchasedQty => Variants.Sum(v => v.PurchasedQty);
    public decimal PurchaseAmount => Variants.Sum(v => v.PurchaseAmount);
    public bool HasPurchase => PurchasedQty > 0;
    public DateTime? LastPurchasedAt => Variants
        .Where(v => v.LastPurchasedAt.HasValue)
        .OrderByDescending(v => v.LastPurchasedAt)
        .Select(v => v.LastPurchasedAt)
        .FirstOrDefault();

    // ── Selling side (cancelled orders excluded) ──────────────────
    public int SoldQty => Variants.Sum(v => v.SoldQty);
    public decimal SoldRevenue => Variants.Sum(v => v.SoldRevenue);
    public decimal SoldCost => Variants.Sum(v => v.SoldCost);
    public int UncostedSoldQty => Variants
        .Where(v => v.SoldQty > 0 && v.AverageCost <= 0)
        .Sum(v => v.SoldQty);
    public decimal CostedSoldRevenue => Variants
        .Where(v => v.AverageCost > 0)
        .Sum(v => v.SoldRevenue);

    /// <summary>Revenue of sold units minus the purchase cost of those same units.</summary>
    public decimal RealizedProfit => Variants
        .Where(v => v.AverageCost > 0)
        .Sum(v => v.SoldProfit);

    public decimal? RealizedMarginPercent => CostedSoldRevenue > 0
        ? Math.Round(RealizedProfit / CostedSoldRevenue * 100m, 1)
        : null;

    public bool HasCostedSales => Variants.Any(v => v.SoldQty > 0 && v.AverageCost > 0);

    // ── Remaining stock ───────────────────────────────────────────
    public int TotalStock => Variants.Sum(v => v.Stock);
    public decimal StockValue => Variants.Sum(v => v.StockValue);
    public decimal RetailValue => Variants.Sum(v => v.RetailValue);
    public decimal PotentialProfit => Variants
        .Where(v => v.AverageCost > 0)
        .Sum(v => v.RetailValue - v.StockValue);
    public int LowStockCount => Variants.Count(v => v.LowStock);
    public int OutOfStockCount => Variants.Count(v => v.OutOfStock);
    public int ActiveVariantCount => Variants.Count(v => v.IsActive);

    public decimal? SellPriceMin => Variants.Count == 0 ? null : Variants.Min(v => v.SellPrice);
    public decimal? SellPriceMax => Variants.Count == 0 ? null : Variants.Max(v => v.SellPrice);
    public decimal EffectiveSellPrice => DiscountPrice is > 0 ? DiscountPrice.Value : BasePrice;

    public decimal? BuyPriceMin => Variants.Where(v => v.PurchasedQty > 0).Select(v => (decimal?)v.AverageCost).Min();
    public decimal? BuyPriceMax => Variants.Where(v => v.PurchasedQty > 0).Select(v => (decimal?)v.AverageCost).Max();
    public bool HasCost => Variants.Any(v => v.AverageCost > 0);

    public string SellPriceLabel
    {
        get
        {
            if (SellPriceMin is null) return "—";
            return SellPriceMax is not null && SellPriceMax != SellPriceMin
                ? $"৳{SellPriceMin.Value:N0} – ৳{SellPriceMax.Value:N0}"
                : $"৳{SellPriceMin.Value:N0}";
        }
    }

    public string BuyPriceLabel
    {
        get
        {
            if (!HasPurchase || !HasCost) return "No purchase cost";
            return BuyPriceMax is not null && BuyPriceMax != BuyPriceMin
                ? $"৳{BuyPriceMin!.Value:N0} – ৳{BuyPriceMax.Value:N0}"
                : $"৳{BuyPriceMin!.Value:N0}";
        }
    }

    public string StockState => TotalStock <= 0 ? "Out of stock" : LowStockCount > 0 ? "Low stock" : "In stock";
}

/// <summary>One Size + Colour variant inside a <see cref="ProductStockRow"/>.</summary>
public class ProductStockVariantRow
{
    public int VariantId { get; set; }
    public string Sku { get; set; } = "";
    public string Size { get; set; } = "";
    public string Color { get; set; } = "";
    public int Stock { get; set; }
    public int LowStockThreshold { get; set; }
    public decimal SellPrice { get; set; }
    public bool IsActive { get; set; }

    // Buy side: weighted average of every purchase of this variant.
    public int PurchasedQty { get; set; }
    public decimal PurchaseAmount { get; set; }
    public decimal AverageCost => PurchasedQty > 0 ? Math.Round(PurchaseAmount / PurchasedQty, 2) : 0m;
    public DateTime? LastPurchasedAt { get; set; }

    // Sell side: actual quantities and prices from non-cancelled orders.
    public int SoldQty { get; set; }
    public decimal SoldRevenue { get; set; }
    public decimal SoldCost => SoldQty * AverageCost;
    public decimal SoldProfit => SoldRevenue - SoldCost;
    public bool CostMissing => SoldQty > 0 && AverageCost <= 0;

    public decimal StockValue => Stock * AverageCost;
    public decimal RetailValue => Stock * SellPrice;
    public decimal UnitProfit => SellPrice - AverageCost;
    public decimal? MarginPercent => AverageCost > 0 && SellPrice > 0
        ? Math.Round(UnitProfit / SellPrice * 100m, 1)
        : null;

    public bool OutOfStock => Stock <= 0;
    public bool LowStock => !OutOfStock && Stock <= LowStockThreshold;
}
