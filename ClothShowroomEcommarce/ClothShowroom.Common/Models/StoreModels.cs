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
