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
    /// <summary>Comma separated synonyms and alternate spellings used by storefront search.</summary>
    public string SearchKeywords { get; set; } = "";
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
    public string Area { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string IpAddress { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Username/password login for a storefront customer. One account maps to one
/// customer profile so orders and addresses stay connected to the same person.
/// </summary>
public class CustomerAccount
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public string Username { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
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
    public string Area { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string IpAddress { get; set; } = "";
    public string VisitorKey { get; set; } = "";
    public string Note { get; set; } = "";
    public string HandledBy { get; set; } = "";

    // Payment intent captured at checkout (customer side).
    public PaymentMethod RequestedPaymentMethod { get; set; } = PaymentMethod.Cash;
    public string PaymentSender { get; set; } = "";
    public string PaymentReference { get; set; } = "";
    /// <summary>Hosted-gateway transaction id (bKash paymentID / Nagad paymentReferenceId / simulation id).</summary>
    public string GatewayPaymentId { get; set; } = "";

    public List<OrderItem> Items { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();
    public List<OrderStatusEvent> StatusEvents { get; set; } = new();

    /// <summary>True when the customer chose bKash/Nagad and money is still unverified.</summary>
    [NotMapped] public bool AwaitingOnlinePayment =>
        (RequestedPaymentMethod == PaymentMethod.Bkash || RequestedPaymentMethod == PaymentMethod.Nagad)
        && PaidAmount <= 0;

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

/// <summary>
/// One entry in an order's journey (placed, confirmed, packed, shipped…).
/// Kept separate so the customer-facing timeline shows real timestamps.
/// </summary>
public class OrderStatusEvent
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public OrderStatus Status { get; set; }
    public string Note { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class ChatConversation
{
    public int Id { get; set; }
    public string VisitorKey { get; set; } = "";
    public int? CustomerId { get; set; }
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

/// <summary>
/// One row per storefront browser (visitor key) with the best known IP based
/// location plus optional GPS coordinates shared by the customer.
/// </summary>
public class VisitorSession
{
    public int Id { get; set; }
    public string VisitorKey { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string Country { get; set; } = "";
    public string Region { get; set; } = "";
    public string City { get; set; } = "";
    public string Area { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>"ip", "gps" or "checkout".</summary>
    public string GeoSource { get; set; } = "";
    public string UserAgent { get; set; } = "";
    public int VisitCount { get; set; } = 1;
    public DateTime FirstSeenAt { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Every storefront search term, the result count and where it came from.</summary>
public class SearchLog
{
    public int Id { get; set; }
    public string VisitorKey { get; set; } = "";
    public string Term { get; set; } = "";
    public string NormalizedTerm { get; set; } = "";
    /// <summary>Product name the search actually resolved to (typo tolerant matching).</summary>
    public string MatchedTerm { get; set; } = "";
    public bool WasFuzzy { get; set; }
    public string CategorySlug { get; set; } = "";
    public int ResultCount { get; set; }
    public string IpAddress { get; set; } = "";
    public string City { get; set; } = "";
    public string Area { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Latest known state of a visitor's shopping cart. Updated in place while the
/// cart is active, then marked converted (order placed) or cleared (emptied).
/// An Active snapshot with no update for 6+ hours is reported as abandoned.
/// </summary>
public class CartSnapshot
{
    public int Id { get; set; }
    public string VisitorKey { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string CustomerPhone { get; set; } = "";
    public string City { get; set; } = "";
    public string Area { get; set; } = "";
    public int TotalQuantity { get; set; }
    public decimal TotalAmount { get; set; }
    public CartSnapshotStatus Status { get; set; } = CartSnapshotStatus.Active;
    public int? OrderId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ConvertedAt { get; set; }
    public List<CartSnapshotItem> Items { get; set; } = new();

    [NotMapped] public int LineCount => Items.Count;
}

public class CartSnapshotItem
{
    public int Id { get; set; }
    public int CartSnapshotId { get; set; }
    public CartSnapshot? Snapshot { get; set; }
    public int ProductVariantId { get; set; }
    public int ProductId { get; set; }
    public string ProductName { get; set; } = "";
    public string Options { get; set; } = "";
    public string ImageUrl { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
    public decimal LineTotal => UnitPrice * Quantity;
}

public class Supplier
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    public string Address { get; set; } = "";
    public string Notes { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<Purchase> Purchases { get; set; } = new();
}

public class Purchase
{
    public int Id { get; set; }
    public string PurchaseNumber { get; set; } = "";
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public DateTime PurchaseDate { get; set; } = DateTime.UtcNow;
    public string InvoiceNumber { get; set; } = "";
    public decimal Subtotal { get; set; }
    public decimal Discount { get; set; }
    public decimal OtherCost { get; set; }
    public decimal TotalAmount { get; set; }
    public string Note { get; set; } = "";
    public string PurchasedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<PurchaseItem> Items { get; set; } = new();
    public List<SupplierPayment> Payments { get; set; } = new();

    [NotMapped] public decimal PaidAmount => Payments.Sum(p => p.Amount);
    [NotMapped] public decimal DueAmount => Math.Max(0, TotalAmount - PaidAmount);
    [NotMapped] public PaymentStatus PaymentState =>
        PaidAmount <= 0 ? PaymentStatus.Unpaid
        : PaidAmount >= TotalAmount ? PaymentStatus.Paid
        : PaymentStatus.Partial;
    [NotMapped] public int TotalQuantity => Items.Sum(i => i.Quantity);
}

public class PurchaseItem
{
    public int Id { get; set; }
    public int PurchaseId { get; set; }
    public Purchase? Purchase { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int ProductVariantId { get; set; }
    public ProductVariant? ProductVariant { get; set; }
    public string ProductName { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Size { get; set; } = "";
    public string Color { get; set; } = "";
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }

    [NotMapped] public decimal LineTotal => UnitCost * Quantity;
}

public class SupplierPayment
{
    public int Id { get; set; }
    public int PurchaseId { get; set; }
    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public DateTime PaidAt { get; set; } = DateTime.UtcNow;
    public string PaidBy { get; set; } = "";
    public string Reference { get; set; } = "";
    public string Note { get; set; } = "";
}

public class StockMovement
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int ProductVariantId { get; set; }
    public string ProductName { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Size { get; set; } = "";
    public string Color { get; set; } = "";
    public StockMovementType MovementType { get; set; }
    public int QuantityChange { get; set; }
    public int StockAfter { get; set; }
    public decimal UnitAmount { get; set; }
    public string ReferenceNumber { get; set; } = "";
    public string PartyName { get; set; } = "";
    public string Note { get; set; } = "";
    public string PerformedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class AuditLog
{
    public int Id { get; set; }
    public string EntityName { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Action { get; set; } = "";
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public string? UserId { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}

public class ErrorLog
{
    public int Id { get; set; }
    public string Message { get; set; } = "";
    public string? InnerException { get; set; }
    public string? StackTrace { get; set; }
    public string? RequestPath { get; set; }
    public string? UserName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Editable storefront showroom content: the footer "Visit Us" block and the
/// home page "Visit the showroom" section (including an image). A single row
/// (Id = 1) is kept and managed from Admin → Showroom Info.
/// </summary>
public class ShowroomProfile
{
    public const int SingletonId = 1;

    public const string DefaultBrandMark = "C";
    public const string DefaultBrandName = "CLOTHIQUE";
    public const string DefaultBrandTagline = "Cloth Showroom";
    public const string DefaultCategoryEyebrow = "Shop by category";
    public const string DefaultCategoryHeading = "Collections for every wardrobe";
    public const string DefaultCategoryDescription = "From festive panjabi to everyday kurti, find the pieces that fit your story.";
    public const string DefaultFeaturedEyebrow = "Featured edit";
    public const string DefaultFeaturedHeading = "This week's most loved";
    public const string DefaultFeaturedDescription = "Signature pieces chosen by our showroom stylists.";
    public const string DefaultInvoiceThanks = "Thank you for shopping with Clothique";
    public const string DefaultInvoiceReturnNote = "Exchange within 7 days with receipt.";

    public int Id { get; set; } = SingletonId;

    // ── Brand / logo lockup ──────────────────────────────────────────────
    public string BrandMark { get; set; } = DefaultBrandMark;
    public string BrandName { get; set; } = DefaultBrandName;
    public string BrandTagline { get; set; } = DefaultBrandTagline;

    // ── Home page "Shop by category" section ─────────────────────────────
    public string CategoryEyebrow { get; set; } = DefaultCategoryEyebrow;
    public string CategoryHeading { get; set; } = DefaultCategoryHeading;
    public string CategoryDescription { get; set; } = DefaultCategoryDescription;

    // ── Home page "Featured edit" section ────────────────────────────────
    public string FeaturedEyebrow { get; set; } = DefaultFeaturedEyebrow;
    public string FeaturedHeading { get; set; } = DefaultFeaturedHeading;
    public string FeaturedDescription { get; set; } = DefaultFeaturedDescription;

    // ── Invoice receipt footer ───────────────────────────────────────────
    public string InvoiceThanks { get; set; } = DefaultInvoiceThanks;
    public string InvoiceReturnNote { get; set; } = DefaultInvoiceReturnNote;

    // ── Footer ───────────────────────────────────────────────────────────
    public string FooterBlurb { get; set; } = "Premium fabric, thoughtful tailoring and a showroom experience built around you.";
    public string VisitUsTitle { get; set; } = "Visit Us";
    public string Address { get; set; } = "123 Showroom Road,\nDhaka, Bangladesh";
    public string Phone { get; set; } = "+880 1700 000000";
    public string Email { get; set; } = "hello@clothique.local";

    // ── Home page "Visit the showroom" section ───────────────────────────
    public string ShowroomEyebrow { get; set; } = "Visit the showroom";
    public string ShowroomHeading { get; set; } = "Feel the fabric before you decide.";
    public string ShowroomDescription { get; set; } = "Our showroom team can help with sizing, styling and custom tailoring. Walk in or book a private viewing.";
    public string ShowroomImageUrl { get; set; } = "/images/cotton-panjabi.svg";
    public int? ShowroomImageId { get; set; }
    public StoredImage? ShowroomImage { get; set; }

    public DateTime? UpdatedAt { get; set; }
    public string UpdatedBy { get; set; } = "";
}

public class AppNotification
{
    public int Id { get; set; }
    /// <summary>Staff, Customer, or Visitor (guest chat).</summary>
    public string RecipientType { get; set; } = "";
    public int? RecipientUserId { get; set; }
    public int? CustomerId { get; set; }
    public string VisitorKey { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string Url { get; set; } = "";
    public int? OrderId { get; set; }
    public int? ChatConversationId { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}