using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;

namespace ClothShowroom.DataAccess;

public static class DatabaseSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var passwordHasher = services.GetRequiredService<IPasswordHasher<AppUser>>();

        await SeedUsersAsync(db, passwordHasher);
        if (!await db.Products.AnyAsync()) await SeedProductsAsync(db);
        await SeedCustomersAsync(db);
        if (!await db.Orders.AnyAsync()) await SeedOrdersAsync(db);
    }

    private static async Task SeedUsersAsync(AppDbContext db, IPasswordHasher<AppUser> passwordHasher)
    {
        await SeedUserAsync(db, passwordHasher, "admin", "Administrator", "Admin@123", "Admin");
        await SeedUserAsync(db, passwordHasher, "manager", "Showroom Manager", "Manager@123", "Manager");
    }

    private static async Task SeedUserAsync(
        AppDbContext db,
        IPasswordHasher<AppUser> passwordHasher,
        string username,
        string fullName,
        string password,
        string role)
    {
        if (await db.Users.AnyAsync(x => x.Username == username)) return;

        var user = new AppUser
        {
            Username = username,
            FullName = fullName,
            Role = role,
            IsActive = true
        };
        user.PasswordHash = passwordHasher.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
    }

    private static async Task SeedProductsAsync(AppDbContext db)
    {
        var now = DateTime.UtcNow;
        const string image = "/images/product-placeholder.svg";

        db.Products.AddRange(
            new Product
            {
                Name = "Cotton Panjabi",
                Slug = "cotton-panjabi",
                Description = "Comfortable cotton panjabi for festive and formal occasions.",
                BasePrice = 1450,
                ImageUrl = image,
                CreatedAt = now,
                Variants = new List<ProductVariant>
                {
                    new() { Sku = "CS-PNJ-NV-M", Size = "M", Color = "Navy", Price = 1450, StockQuantity = 25 }
                }
            },
            new Product
            {
                Name = "Formal Shirt",
                Slug = "formal-shirt",
                Description = "Classic formal shirt with a crisp office-ready finish.",
                BasePrice = 1250,
                ImageUrl = image,
                CreatedAt = now,
                Variants = new List<ProductVariant>
                {
                    new() { Sku = "CS-SHT-WH-L", Size = "L", Color = "White", Price = 1250, StockQuantity = 18 }
                }
            },
            new Product
            {
                Name = "Denim Pant",
                Slug = "denim-pant",
                Description = "Durable denim pant with a modern straight fit.",
                BasePrice = 1650,
                ImageUrl = image,
                CreatedAt = now,
                Variants = new List<ProductVariant>
                {
                    new() { Sku = "CS-DNM-BK-32", Size = "32", Color = "Black", Price = 1650, StockQuantity = 20 }
                }
            },
            new Product
            {
                Name = "Printed Kurti",
                Slug = "printed-kurti",
                Description = "Lightweight printed kurti made for everyday styling.",
                BasePrice = 1100,
                ImageUrl = image,
                CreatedAt = now,
                Variants = new List<ProductVariant>
                {
                    new() { Sku = "CS-KRT-RD-M", Size = "M", Color = "Red", Price = 1100, StockQuantity = 15 }
                }
            },
            new Product
            {
                Name = "Casual T-Shirt",
                Slug = "casual-t-shirt",
                Description = "Soft cotton casual T-shirt for daily wear.",
                BasePrice = 650,
                ImageUrl = image,
                CreatedAt = now,
                Variants = new List<ProductVariant>
                {
                    new() { Sku = "CS-TEE-GR-L", Size = "L", Color = "Green", Price = 650, StockQuantity = 30 }
                }
            });

        await db.SaveChangesAsync();
    }

    private static async Task SeedCustomersAsync(AppDbContext db)
    {
        var now = DateTime.UtcNow;
        if (!await db.Customers.AnyAsync(x => x.Phone == "01711000001"))
        {
            db.Customers.Add(new Customer
            {
                FullName = "Rahim Uddin",
                Phone = "01711000001",
                Email = "rahim@example.com",
                Address = "House 12, Road 4, Dhanmondi, Dhaka",
                CreatedAt = now.AddDays(-10)
            });
        }

        if (!await db.Customers.AnyAsync(x => x.Phone == "01822000002"))
        {
            db.Customers.Add(new Customer
            {
                FullName = "Karim Ahmed",
                Phone = "01822000002",
                Email = "karim@example.com",
                Address = "House 45, Road 9, Uttara, Dhaka",
                CreatedAt = now.AddDays(-8)
            });
        }

        await db.SaveChangesAsync();
    }

    private static async Task SeedOrdersAsync(AppDbContext db)
    {
        var variants = await db.ProductVariants.Include(x => x.Product).ToDictionaryAsync(x => x.Sku);
        var rahim = await db.Customers.SingleOrDefaultAsync(x => x.Phone == "01711000001");
        var karim = await db.Customers.SingleOrDefaultAsync(x => x.Phone == "01822000002");
        if (rahim is null || karim is null) return;
        if (!variants.TryGetValue("CS-PNJ-NV-M", out var panjabi)
            || !variants.TryGetValue("CS-TEE-GR-L", out var tshirt)
            || !variants.TryGetValue("CS-SHT-WH-L", out var shirt)) return;

        var now = DateTime.UtcNow;
        var paidOrder = new Order
        {
            CustomerId = rahim.Id,
            CreatedAt = now.AddDays(-2),
            Status = OrderStatus.Paid
        };
        paidOrder.Items.Add(CreateItem(panjabi!, 1));
        paidOrder.Items.Add(CreateItem(tshirt!, 2));
        paidOrder.TotalAmount = paidOrder.Items.Sum(x => x.LineTotal);
        paidOrder.Payments.Add(new Payment
        {
            Amount = paidOrder.TotalAmount,
            Method = PaymentMethod.Cash,
            PaidAt = now.AddDays(-2),
            CollectedBy = "admin",
            Note = "Paid in full at showroom."
        });

        var pendingOrder = new Order
        {
            CustomerId = karim.Id,
            CreatedAt = now.AddDays(-1),
            Status = OrderStatus.Pending
        };
        pendingOrder.Items.Add(CreateItem(shirt!, 2));
        pendingOrder.TotalAmount = pendingOrder.Items.Sum(x => x.LineTotal);
        pendingOrder.Payments.Add(new Payment
        {
            Amount = 500,
            Method = PaymentMethod.MobileBanking,
            PaidAt = now.AddDays(-1),
            CollectedBy = "manager",
            Note = "Advance payment received."
        });

        db.Orders.AddRange(paidOrder, pendingOrder);
        await db.SaveChangesAsync();
    }

    private static OrderItem CreateItem(ProductVariant variant, int quantity) => new()
    {
        ProductVariantId = variant.Id,
        ProductName = variant.Product?.Name ?? "",
        Sku = variant.Sku,
        Options = $"{variant.Size} / {variant.Color}",
        UnitPrice = variant.Price,
        Quantity = quantity
    };
}
