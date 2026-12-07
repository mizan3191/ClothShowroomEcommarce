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
    public string Note { get; set; } = "";
    public string HandledBy { get; set; } = "";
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
