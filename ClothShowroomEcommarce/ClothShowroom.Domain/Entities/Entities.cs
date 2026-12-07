namespace ClothShowroom.Domain.Entities;

using System.ComponentModel.DataAnnotations.Schema;
using ClothShowroom.Domain.Enums;

public class StoredImage
{
    public int Id { get; set; }
    public string FileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public byte[] Data { get; set; } = Array.Empty<byte>();
    public long Size { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Description { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public int? StoredImageId { get; set; }
    public StoredImage? StoredImage { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public int? ParentCategoryId { get; set; }
    public Category? ParentCategory { get; set; }
    public List<Category> Children { get; set; } = new();
    public List<Product> Products { get; set; } = new();

    [NotMapped] public bool IsSubCategory => ParentCategoryId is not null;
    [NotMapped] public string NavLabel => Name.Replace("'s Fashion", "");
    [NotMapped] public int ActiveProductCount =>
        Products.Count(p => p.IsActive) + Children.Sum(c => c.ActiveProductCount);
}

public class Product
{
    public int Id { get; set; }
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    public string Name { get; set; } = "";
    public string Slug { get; set; } = "";
    public string Description { get; set; } = "";
    public string Brand { get; set; } = "";
    public string Fabric { get; set; } = "";
    public decimal BasePrice { get; set; }
    public decimal? DiscountPrice { get; set; }
    public string ImageUrl { get; set; } = "";
    public bool IsFeatured { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public List<ProductVariant> Variants { get; set; } = new();
    public List<ProductImage> Images { get; set; } = new();

    [NotMapped] public decimal EffectivePrice => DiscountPrice is > 0 ? DiscountPrice.Value : BasePrice;
    [NotMapped] public int TotalStock => Variants.Sum(v => v.StockQuantity);
    [NotMapped] public bool HasDiscount => DiscountPrice is > 0 && DiscountPrice < BasePrice;
}

public class ProductImage
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int StoredImageId { get; set; }
    public StoredImage? StoredImage { get; set; }
    public bool IsPrimary { get; set; }
    public int DisplayOrder { get; set; }

    [NotMapped] public string Url => $"/api/images/{StoredImageId}";
}

public class ProductVariant
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public string Sku { get; set; } = "";
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
    public int LowStockThreshold { get; set; } = 5;
    public string Size { get; set; } = "";
    public string Color { get; set; } = "";
    public bool IsActive { get; set; } = true;
}

public class Customer
{
    public int Id { get; set; }
    public string FullName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public string City { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Order
{
    public int Id { get; set; }
    public string OrderNumber { get; set; } = "";
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public OrderChannel Channel { get; set; } = OrderChannel.Online;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public decimal Subtotal { get; set; }
    public decimal DeliveryCharge { get; set; }
    public decimal Discount { get; set; }
    public decimal TotalAmount { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public string ContactName { get; set; } = "";
    public string ContactPhone { get; set; } = "";
    public string DeliveryAddress { get; set; } = "";
    public string City { get; set; } = "";
    public string Note { get; set; } = "";
    public string HandledBy { get; set; } = "";
    public List<OrderItem> Items { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();

    [NotMapped] public decimal PaidAmount => Payments.Sum(p => p.Amount);
    [NotMapped] public decimal DueAmount => Math.Max(0, TotalAmount - PaidAmount);
    [NotMapped] public PaymentStatus PaymentState =>
        PaidAmount <= 0 ? PaymentStatus.Unpaid
        : PaidAmount >= TotalAmount ? PaymentStatus.Paid
        : PaymentStatus.Partial;
    [NotMapped] public int ItemCount => Items.Sum(i => i.Quantity);
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public int ProductVariantId { get; set; }
    public string ProductName { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Options { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
}

public class Payment
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public DateTime PaidAt { get; set; } = DateTime.UtcNow;
    public string CollectedBy { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Note { get; set; } = "";
}

public class ChatConversation
{
    public int Id { get; set; }
    public string VisitorKey { get; set; } = "";
    public string CustomerName { get; set; } = "Guest";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime LastMessageAt { get; set; } = DateTime.UtcNow;
    public bool IsClosed { get; set; }
    public int StaffUnread { get; set; }
    public int CustomerUnread { get; set; }
    public List<ChatMessage> Messages { get; set; } = new();

    [NotMapped] public ChatMessage? LastMessage => Messages.OrderByDescending(m => m.Id).FirstOrDefault();
    [NotMapped] public string LastMessagePreview => LastMessage?.Body ?? "No messages yet";
    [NotMapped] public string Initial => CustomerName.Length > 0 ? CustomerName[0].ToString().ToUpperInvariant() : "G";
}

public class ChatMessage
{
    public int Id { get; set; }
    public int ChatConversationId { get; set; }
    public ChatConversation? Conversation { get; set; }
    public bool FromStaff { get; set; }
    public string AuthorName { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AppUser
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "";

    /// <summary>Comma separated staff page keys, or "*" for full access.</summary>
    public string AllowedPages { get; set; } = "";

    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
}

public class CartLine
{
    public int ProductVariantId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public string Options { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public int AvailableStock { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
}
