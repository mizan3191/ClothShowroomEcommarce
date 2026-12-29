using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Widgets;

namespace ClothShowroom.DataAccess;

public class AppDbContext : DbContext
{
    private static readonly JsonSerializerOptions AuditJson = new() { WriteIndented = true };

    // High-volume storefront telemetry and the log tables themselves are deliberately
    // left out so the audit page stays focused on staff actions.
    private static readonly HashSet<string> AuditEntityNames = new(StringComparer.Ordinal)
    {
        nameof(Category), nameof(Product), nameof(ProductVariant), nameof(Supplier),
        nameof(Purchase), nameof(PurchaseItem), nameof(SupplierPayment), nameof(StockMovement),
        nameof(AppUser), nameof(Order), nameof(Payment), nameof(ShowroomProfile)
    };

    private static readonly HashSet<string> AuditIgnoredProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "RowVersion", "Subject",
        "Token", "AccessToken", "RefreshToken", "ClientSecret"
    };

    private readonly IHttpContextAccessor? _http;

    public AppDbContext(DbContextOptions<AppDbContext> options, IHttpContextAccessor? http = null)
        : base(options)
    {
        _http = http;
    }

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductVariant> ProductVariants => Set<ProductVariant>();
    public DbSet<ProductImage> ProductImages => Set<ProductImage>();
    public DbSet<StoredImage> StoredImages => Set<StoredImage>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerAccount> CustomerAccounts => Set<CustomerAccount>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<OrderStatusEvent> OrderStatusEvents => Set<OrderStatusEvent>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<VisitorSession> VisitorSessions => Set<VisitorSession>();
    public DbSet<SearchLog> SearchLogs => Set<SearchLog>();
    public DbSet<CartSnapshot> CartSnapshots => Set<CartSnapshot>();
    public DbSet<CartSnapshotItem> CartSnapshotItems => Set<CartSnapshotItem>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ErrorLog> ErrorLogs => Set<ErrorLog>();
    public DbSet<AppNotification> Notifications => Set<AppNotification>();
    public DbSet<ShowroomProfile> ShowroomProfiles => Set<ShowroomProfile>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Purchase> Purchases => Set<Purchase>();
    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();
    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Widget> Widgets => Set<Widget>();

    private sealed record AuditSnapshot(
        EntityEntry Entry,
        string EntityName,
        string Action,
        string? OldValues,
        string? NewValues);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var snapshots = CaptureAuditSnapshots();
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        TryWriteAuditLogs(snapshots);
        return result;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var snapshots = CaptureAuditSnapshots();
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        await TryWriteAuditLogsAsync(snapshots, cancellationToken);
        return result;
    }

    private List<AuditSnapshot> CaptureAuditSnapshots()
    {
        ChangeTracker.DetectChanges();
        var snapshots = new List<AuditSnapshot>();

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;

            var entityName = entry.Metadata.ClrType.Name;
            if (!AuditEntityNames.Contains(entityName)) continue;

            var oldValues = entry.State is EntityState.Modified or EntityState.Deleted
                ? SerializeValues(entry, original: true)
                : null;
            var newValues = entry.State is EntityState.Added or EntityState.Modified
                ? SerializeValues(entry, original: false)
                : null;

            var changed = entry.State == EntityState.Modified
                ? entry.Properties.Where(p => p.IsModified && !AuditIgnoredProperties.Contains(p.Metadata.Name))
                    .Select(p => p.Metadata.Name).ToArray()
                : Array.Empty<string>();

            var action = entry.State switch
            {
                EntityState.Added => "Created",
                EntityState.Deleted => "Deleted",
                _ => changed.Length == 0 ? "Updated" : "Updated: " + string.Join(", ", changed)
            };

            snapshots.Add(new AuditSnapshot(
                entry,
                entityName,
                Truncate(action, 300)!,
                oldValues,
                newValues));
        }

        return snapshots;
    }

    private static string? SerializeValues(EntityEntry entry, bool original)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var property in entry.Properties)
        {
            if (property.Metadata.IsPrimaryKey()) continue;
            if (AuditIgnoredProperties.Contains(property.Metadata.Name)) continue;

            var changed = entry.State == EntityState.Modified && !property.IsModified;
            if (changed) continue;

            var value = original ? property.OriginalValue : property.CurrentValue;
            values[property.Metadata.Name] = value;
        }

        return values.Count == 0 ? null : JsonSerializer.Serialize(values, AuditJson);
    }

    private void TryWriteAuditLogs(IReadOnlyList<AuditSnapshot> snapshots)
    {
        if (snapshots.Count == 0) return;

        var actor = _http?.HttpContext?.User?.Identity?.Name;

        try
        {
            AddAuditLogs(snapshots, actor);
            base.SaveChanges();
        }
        catch
        {
            DetachPendingAuditLogs();
        }
    }

    private async Task TryWriteAuditLogsAsync(IReadOnlyList<AuditSnapshot> snapshots, CancellationToken cancellationToken)
    {
        if (snapshots.Count == 0) return;

        var actor = _http?.HttpContext?.User?.Identity?.Name;

        try
        {
            AddAuditLogs(snapshots, actor);
            await base.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            DetachPendingAuditLogs();
        }
    }

    private void AddAuditLogs(IReadOnlyList<AuditSnapshot> snapshots, string? actor)
    {
        foreach (var snapshot in snapshots)
        {
            var entityId = string.Join(",", snapshot.Entry.Properties
                .Where(p => p.Metadata.IsPrimaryKey())
                .Select(p => p.CurrentValue?.ToString() ?? ""));

            AuditLogs.Add(new AuditLog
            {
                EntityName = snapshot.EntityName,
                EntityId = Truncate(entityId, 120) ?? "",
                Action = snapshot.Action,
                OldValues = snapshot.OldValues,
                NewValues = snapshot.NewValues,
                UserId = Truncate(string.IsNullOrWhiteSpace(actor) ? "system" : actor, 200),
                Timestamp = DateTime.UtcNow
            });
        }
    }

    private void DetachPendingAuditLogs()
    {
        // Auditing must never block the business operation that was just saved.
        foreach (var entry in ChangeTracker.Entries<AuditLog>().Where(e => e.State == EntityState.Added).ToList())
        {
            entry.State = EntityState.Detached;
        }
    }

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) || value.Length <= max ? value : value[..max];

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

        modelBuilder.Entity<CustomerAccount>(e =>
        {
            e.Property(x => x.Username).HasMaxLength(80).IsRequired();
            e.Property(x => x.PasswordHash).HasMaxLength(500).IsRequired();
            e.HasIndex(x => x.Username).IsUnique();
            e.HasIndex(x => x.CustomerId).IsUnique();
            e.HasOne(x => x.Customer).WithOne()
                .HasForeignKey<CustomerAccount>(x => x.CustomerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Order>(e =>
        {            e.Property(x => x.OrderNumber).HasMaxLength(40);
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
            e.Property(x => x.PaymentSender).HasMaxLength(40);
            e.Property(x => x.PaymentReference).HasMaxLength(80);
            e.Property(x => x.GatewayPaymentId).HasMaxLength(120);
            e.HasIndex(x => x.GatewayPaymentId);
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

        modelBuilder.Entity<OrderStatusEvent>(e =>
        {
            e.Property(x => x.Note).HasMaxLength(200);
            e.HasOne<Order>().WithMany(o => o.StatusEvents).HasForeignKey(x => x.OrderId);
            e.HasIndex(x => new { x.OrderId, x.CreatedAt });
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

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.Property(x => x.EntityName).HasMaxLength(120);
            e.Property(x => x.EntityId).HasMaxLength(120);
            e.Property(x => x.Action).HasMaxLength(300);
            e.Property(x => x.UserId).HasMaxLength(200);
            e.HasIndex(x => x.Timestamp);
        });

        modelBuilder.Entity<ErrorLog>(e =>
        {
            e.Property(x => x.Message).HasMaxLength(2000);
            e.Property(x => x.RequestPath).HasMaxLength(500);
            e.Property(x => x.UserName).HasMaxLength(200);
            e.HasIndex(x => x.CreatedAt);
        });
        modelBuilder.Entity<AppNotification>(e =>
        {
            e.Property(x => x.RecipientType).HasMaxLength(20);
            e.Property(x => x.VisitorKey).HasMaxLength(80);
            e.Property(x => x.Kind).HasMaxLength(40);
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Message).HasMaxLength(500);
            e.Property(x => x.Url).HasMaxLength(300);
            e.HasIndex(x => new { x.RecipientType, x.CustomerId, x.IsRead, x.CreatedAt });
            e.HasIndex(x => new { x.RecipientType, x.VisitorKey, x.IsRead, x.CreatedAt });
            e.HasIndex(x => new { x.RecipientType, x.IsRead, x.CreatedAt });
        });

        modelBuilder.Entity<ShowroomProfile>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.BrandMark).HasMaxLength(2);
            e.Property(x => x.BrandName).HasMaxLength(60);
            e.Property(x => x.BrandTagline).HasMaxLength(80);
            e.Property(x => x.CategoryEyebrow).HasMaxLength(120);
            e.Property(x => x.CategoryHeading).HasMaxLength(200);
            e.Property(x => x.CategoryDescription).HasMaxLength(1000);
            e.Property(x => x.FeaturedEyebrow).HasMaxLength(120);
            e.Property(x => x.FeaturedHeading).HasMaxLength(200);
            e.Property(x => x.FeaturedDescription).HasMaxLength(1000);
            e.Property(x => x.InvoiceThanks).HasMaxLength(200);
            e.Property(x => x.InvoiceReturnNote).HasMaxLength(300);
            e.Property(x => x.FooterBlurb).HasMaxLength(400);
            e.Property(x => x.VisitUsTitle).HasMaxLength(80);
            e.Property(x => x.Address).HasMaxLength(400);
            e.Property(x => x.Phone).HasMaxLength(80);
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.ShowroomEyebrow).HasMaxLength(120);
            e.Property(x => x.ShowroomHeading).HasMaxLength(200);
            e.Property(x => x.ShowroomDescription).HasMaxLength(1000);
            e.Property(x => x.ShowroomImageUrl).HasMaxLength(500);
            e.Property(x => x.UpdatedBy).HasMaxLength(120);
            e.HasOne(x => x.ShowroomImage).WithMany()
                .HasForeignKey(x => x.ShowroomImageId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Widget>(e =>
        {
            e.ToTable("Widgets");
            e.Property(x => x.WidgetComponentId).HasConversion<int>();
            e.Property(x => x.WidgetType).HasConversion<int>();
            e.HasIndex(x => new { x.UserId, x.WidgetComponentId }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.WidgetOrder });
            e.HasOne<AppUser>().WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
