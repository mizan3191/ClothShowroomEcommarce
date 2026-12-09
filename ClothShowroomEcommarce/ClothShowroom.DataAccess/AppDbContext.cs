using Microsoft.EntityFrameworkCore;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<StoredImage> StoredImages => Set<StoredImage>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<VisitorSession> VisitorSessions => Set<VisitorSession>();
    public DbSet<SearchLog> SearchLogs => Set<SearchLog>();
    public DbSet<CartSnapshot> CartSnapshots => Set<CartSnapshot>();
    public DbSet<CartSnapshotItem> CartSnapshotItems => Set<CartSnapshotItem>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();
    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<StoredImage>(e =>
        {
            e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.ContentType).HasMaxLength(100).IsRequired();
            e.Property(x => x.Data).IsRequired();
        });

        modelBuilder.Entity<Category>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.Slug).HasMaxLength(170);
            e.Property(x => x.ImageUrl).HasMaxLength(500);
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasOne(x => x.ParentCategory).WithMany(c => c.Children)
                .HasForeignKey(x => x.ParentCategoryId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.StoredImage).WithMany()
                .HasForeignKey(x => x.StoredImageId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Slug).HasMaxLength(220);
            e.Property(x => x.Brand).HasMaxLength(120);
            e.Property(x => x.Fabric).HasMaxLength(120);
            e.Property(x => x.SearchKeywords).HasMaxLength(400);
            e.Property(x => x.ImageUrl).HasMaxLength(500);
            e.Property(x => x.BasePrice).HasPrecision(18, 2);
            e.Property(x => x.DiscountPrice).HasPrecision(18, 2);
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasOne(x => x.Category).WithMany(c => c.Products).HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ProductImage>(e =>
        {
            e.HasOne(x => x.Product).WithMany(p => p.Images)
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.StoredImage).WithMany()
                .HasForeignKey(x => x.StoredImageId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.ProductId, x.DisplayOrder });
        });

        modelBuilder.Entity<ProductVariant>(e =>
        {
            e.Property(x => x.Sku).HasMaxLength(80);
            e.Property(x => x.Price).HasPrecision(18, 2);
            e.Property(x => x.Size).HasMaxLength(40);
            e.Property(x => x.Color).HasMaxLength(40);
            e.HasIndex(x => x.Sku).IsUnique();
            e.HasOne(x => x.Product).WithMany(p => p.Variants).HasForeignKey(x => x.ProductId);
        });

        modelBuilder.Entity<Customer>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(40);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.City).HasMaxLength(120);
            e.Property(x => x.Area).HasMaxLength(160);
            e.Property(x => x.IpAddress).HasMaxLength(60);
            e.Property(x => x.Notes).HasMaxLength(500);
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.Property(x => x.OrderNumber).HasMaxLength(40);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.DeliveryCharge).HasPrecision(18, 2);
            e.Property(x => x.Discount).HasPrecision(18, 2);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.Property(x => x.ContactName).HasMaxLength(200);
            e.Property(x => x.ContactPhone).HasMaxLength(40);
            e.Property(x => x.DeliveryAddress).HasMaxLength(500);
            e.Property(x => x.City).HasMaxLength(120);
            e.Property(x => x.Area).HasMaxLength(160);
            e.Property(x => x.IpAddress).HasMaxLength(60);
            e.Property(x => x.VisitorKey).HasMaxLength(80);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.HandledBy).HasMaxLength(120);
            e.HasIndex(x => x.OrderNumber).IsUnique();
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId);
        });

        modelBuilder.Entity<OrderItem>(e =>
        {
            e.Property(x => x.ProductName).HasMaxLength(200);
            e.Property(x => x.Sku).HasMaxLength(80);
            e.Property(x => x.Options).HasMaxLength(200);
            e.Property(x => x.ImageUrl).HasMaxLength(500);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.HasOne<Order>().WithMany(o => o.Items).HasForeignKey(x => x.OrderId);
        });

        modelBuilder.Entity<Payment>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.CollectedBy).HasMaxLength(100);
            e.Property(x => x.Reference).HasMaxLength(120);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasOne<Order>().WithMany(o => o.Payments).HasForeignKey(x => x.OrderId);
        });

        modelBuilder.Entity<AppUser>(e =>
        {
            e.Property(x => x.Username).HasMaxLength(80);
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(40);
            e.Property(x => x.PasswordHash).HasMaxLength(500);
            e.Property(x => x.Role).HasMaxLength(30);
            e.Property(x => x.AllowedPages).HasMaxLength(500);
            e.HasIndex(x => x.Username).IsUnique();
        });

        modelBuilder.Entity<ChatConversation>(e =>
        {
            e.Property(x => x.VisitorKey).HasMaxLength(80).IsRequired();
            e.Property(x => x.CustomerName).HasMaxLength(150);
            e.HasIndex(x => x.VisitorKey);
            e.HasIndex(x => x.LastMessageAt);
            e.HasMany(x => x.Messages).WithOne(m => m.Conversation)
                .HasForeignKey(m => m.ChatConversationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChatMessage>(e =>
        {
            e.Property(x => x.AuthorName).HasMaxLength(150);
            e.Property(x => x.Body).HasMaxLength(2000).IsRequired();
            e.HasIndex(x => x.ChatConversationId);
        });

        modelBuilder.Entity<VisitorSession>(e =>
        {
            e.Property(x => x.VisitorKey).HasMaxLength(80).IsRequired();
            e.Property(x => x.IpAddress).HasMaxLength(60);
            e.Property(x => x.Country).HasMaxLength(120);
            e.Property(x => x.Region).HasMaxLength(150);
            e.Property(x => x.City).HasMaxLength(120);
            e.Property(x => x.Area).HasMaxLength(160);
            e.Property(x => x.GeoSource).HasMaxLength(20);
            e.Property(x => x.UserAgent).HasMaxLength(300);
            e.HasIndex(x => x.VisitorKey).IsUnique();
            e.HasIndex(x => x.LastSeenAt);
        });

        modelBuilder.Entity<SearchLog>(e =>
        {
            e.Property(x => x.VisitorKey).HasMaxLength(80);
            e.Property(x => x.Term).HasMaxLength(200).IsRequired();
            e.Property(x => x.NormalizedTerm).HasMaxLength(200);
            e.Property(x => x.MatchedTerm).HasMaxLength(200);
            e.Property(x => x.CategorySlug).HasMaxLength(170);
            e.Property(x => x.IpAddress).HasMaxLength(60);
            e.Property(x => x.City).HasMaxLength(120);
            e.Property(x => x.Area).HasMaxLength(160);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.NormalizedTerm);
        });

        modelBuilder.Entity<CartSnapshot>(e =>
        {
            e.Property(x => x.VisitorKey).HasMaxLength(80);
            e.Property(x => x.CustomerName).HasMaxLength(200);
            e.Property(x => x.CustomerPhone).HasMaxLength(40);
            e.Property(x => x.City).HasMaxLength(120);
            e.Property(x => x.Area).HasMaxLength(160);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.HasIndex(x => new { x.VisitorKey, x.Status });
            e.HasIndex(x => x.UpdatedAt);
            e.HasMany(x => x.Items).WithOne(i => i.Snapshot)
                .HasForeignKey(i => i.CartSnapshotId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CartSnapshotItem>(e =>
        {
            e.Property(x => x.ProductName).HasMaxLength(200);
            e.Property(x => x.Options).HasMaxLength(200);
            e.Property(x => x.ImageUrl).HasMaxLength(500);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.HasIndex(x => x.CartSnapshotId);
            e.HasIndex(x => x.ProductVariantId);
        });

        modelBuilder.Entity<Supplier>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.CompanyName).HasMaxLength(200);
            e.Property(x => x.Phone).HasMaxLength(40);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Address).HasMaxLength(500);
            e.Property(x => x.Notes).HasMaxLength(500);
        });

        modelBuilder.Entity<Purchase>(e =>
        {
            e.Property(x => x.PurchaseNumber).HasMaxLength(40).IsRequired();
            e.Property(x => x.InvoiceNumber).HasMaxLength(80);
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.Discount).HasPrecision(18, 2);
            e.Property(x => x.OtherCost).HasPrecision(18, 2);
            e.Property(x => x.TotalAmount).HasPrecision(18, 2);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.PurchasedBy).HasMaxLength(120);
            e.HasIndex(x => x.PurchaseNumber).IsUnique();
            e.HasIndex(x => x.PurchaseDate);
            e.HasOne(x => x.Supplier).WithMany(s => s.Purchases)
                .HasForeignKey(x => x.SupplierId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PurchaseItem>(e =>
        {
            e.Property(x => x.ProductName).HasMaxLength(200);
            e.Property(x => x.Sku).HasMaxLength(80);
            e.Property(x => x.Size).HasMaxLength(40);
            e.Property(x => x.Color).HasMaxLength(40);
            e.Property(x => x.UnitCost).HasPrecision(18, 2);
            e.HasOne(x => x.Purchase).WithMany(p => p.Items)
                .HasForeignKey(x => x.PurchaseId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany()
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ProductVariant).WithMany()
                .HasForeignKey(x => x.ProductVariantId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SupplierPayment>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.PaidBy).HasMaxLength(120);
            e.Property(x => x.Reference).HasMaxLength(120);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasOne<Purchase>().WithMany(p => p.Payments)
                .HasForeignKey(x => x.PurchaseId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StockMovement>(e =>
        {
            e.Property(x => x.ProductName).HasMaxLength(200);
            e.Property(x => x.Sku).HasMaxLength(80);
            e.Property(x => x.Size).HasMaxLength(40);
            e.Property(x => x.Color).HasMaxLength(40);
            e.Property(x => x.UnitAmount).HasPrecision(18, 2);
            e.Property(x => x.ReferenceNumber).HasMaxLength(60);
            e.Property(x => x.PartyName).HasMaxLength(200);
            e.Property(x => x.Note).HasMaxLength(500);
            e.Property(x => x.PerformedBy).HasMaxLength(120);
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => x.ProductId);
            e.HasIndex(x => x.ProductVariantId);
        });
    }
}
