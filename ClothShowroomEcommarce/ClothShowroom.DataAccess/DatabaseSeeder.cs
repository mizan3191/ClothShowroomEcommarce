using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;
using ClothShowroom.Domain.Security;
using ClothShowroom.Domain.Widgets;

namespace ClothShowroom.DataAccess;

public static class DatabaseSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AppDbContext>();
        var passwordHasher = services.GetRequiredService<IPasswordHasher<AppUser>>();

        await SeedUsersAsync(db, passwordHasher);
        await SeedCategoriesAsync(db);
        await SeedProductsAsync(db);
        await SeedCustomersAsync(db);
        await SeedSuppliersAsync(db);
        if (!await db.Orders.AnyAsync()) await SeedOrdersAsync(db);
        await SeedChatAsync(db);
        await SeedShowroomProfileAsync(db);
        await SeedWidgetsAsync(db);
    }

    /// <summary>
    /// One-time seed: when the Widgets table is empty (fresh install or first
    /// run after the AddDashboardWidgets migration), give every existing staff
    /// account the default dashboard widgets for its role.
    /// </summary>
    private static async Task SeedWidgetsAsync(AppDbContext db)
    {
        if (await db.Widgets.AnyAsync()) return;

        var users = await db.Users.AsNoTracking().Select(u => new { u.Id, u.Role }).ToListAsync();
        foreach (var user in users)
        {
            int order = 1;
            foreach (var (component, type) in WidgetExtensions.GetRoleDefaults(user.Role))
            {
                db.Widgets.Add(new Widget
                {
                    UserId = user.Id,
                    WidgetComponentId = component,
                    WidgetType = type,
                    WidgetOrder = order++
                });
            }
        }
        await db.SaveChangesAsync();
    }

    private static async Task SeedShowroomProfileAsync(AppDbContext db)
    {
        if (await db.ShowroomProfiles.AnyAsync()) return;

        db.ShowroomProfiles.Add(new ShowroomProfile
        {
            Id = ShowroomProfile.SingletonId,
            UpdatedAt = DateTime.UtcNow,
            UpdatedBy = "seed"
        });
        await db.SaveChangesAsync();
    }

    private static async Task SeedUsersAsync(AppDbContext db, IPasswordHasher<AppUser> passwordHasher)
    {
        await SeedUserAsync(db, passwordHasher, "admin", "Administrator", "admin@clothique.local", "01700000001", "Admin@123", "Admin");
        await SeedUserAsync(db, passwordHasher, "manager", "Showroom Manager", "manager@clothique.local", "01700000002", "Manager@123", "Manager");
        await SeedUserAsync(db, passwordHasher, "cashier", "Showroom Cashier", "cashier@clothique.local", "01700000003", "Cashier@123", "Cashier");
    }

    private static async Task SeedUserAsync(
        AppDbContext db,
        IPasswordHasher<AppUser> passwordHasher,
        string username,
        string fullName,
        string email,
        string phone,
        string password,
        string role)
    {
        if (await db.Users.AnyAsync(x => x.Username == username)) return;

        var user = new AppUser
        {
            Username = username,
            FullName = fullName,
            Email = email,
            Phone = phone,
            Role = role,
            AllowedPages = role == "Admin" ? StaffPages.All : StaffPages.Serialize(StaffPages.DefaultsFor(role)),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
        user.PasswordHash = passwordHasher.HashPassword(user, password);
        db.Users.Add(user);
        await db.SaveChangesAsync();
    }

    private static async Task SeedCategoriesAsync(AppDbContext db)
    {
        if (await db.Categories.AnyAsync()) return;

        db.Categories.AddRange(
            new Category { Name = "Men's Fashion", Slug = "mens-fashion", Description = "Panjabi, shirts, pants and everyday essentials.", ImageUrl = "/images/cat-mens.svg", DisplayOrder = 1 },
            new Category { Name = "Women's Fashion", Slug = "womens-fashion", Description = "Kurti, saree and curated seasonal edits.", ImageUrl = "/images/cat-womens.svg", DisplayOrder = 2 },
            new Category { Name = "Kids", Slug = "kids", Description = "Comfortable styles for little ones.", ImageUrl = "/images/cat-kids.svg", DisplayOrder = 3 },
            new Category { Name = "Accessories", Slug = "accessories", Description = "Shawls, scarves and finishing touches.", ImageUrl = "/images/cat-accessories.svg", DisplayOrder = 4 }
        );
        await db.SaveChangesAsync();

        var parents = await db.Categories.Where(c => c.ParentCategoryId == null).ToDictionaryAsync(c => c.Slug);

        Category Child(string name, string slug, string parentSlug, int order, string description) => new()
        {
            Name = name,
            Slug = slug,
            Description = description,
            ImageUrl = parents.TryGetValue(parentSlug, out var p) ? p.ImageUrl : "",
            DisplayOrder = order,
            ParentCategoryId = parents.TryGetValue(parentSlug, out var parent) ? parent.Id : null
        };

        db.Categories.AddRange(
            Child("Shirt", "mens-shirt", "mens-fashion", 1, "Formal and office-ready shirts."),
            Child("T-Shirt", "mens-t-shirt", "mens-fashion", 2, "Everyday cotton tees and relaxed fits."),
            Child("Polo", "mens-polo", "mens-fashion", 3, "Smart-casual polo shirts."),
            Child("Panjabi", "mens-panjabi", "mens-fashion", 4, "Festive and formal panjabi."),
            Child("Pant", "mens-pant", "mens-fashion", 5, "Chinos, denim and tailored trousers."),

            Child("Saree", "womens-saree", "womens-fashion", 1, "Handloom and festive sarees."),
            Child("Kurti", "womens-kurti", "womens-fashion", 2, "Printed and embroidered kurti."),
            Child("Three Piece", "womens-three-piece", "womens-fashion", 3, "Coordinated three-piece sets."),
            Child("Dress", "womens-dress", "womens-fashion", 4, "Day dresses and evening edits."),

            Child("Frock", "kids-frock", "kids", 1, "Playful frocks for little ones."),
            Child("T-Shirt", "kids-t-shirt", "kids", 2, "Soft cotton tees for kids."),
            Child("Pant", "kids-pant", "kids", 3, "Comfortable everyday pants."),

            Child("Shawl", "accessories-shawl", "accessories", 1, "Embroidered and woven shawls."),
            Child("Scarf", "accessories-scarf", "accessories", 2, "Lightweight scarves and stoles."),
            Child("Belt", "accessories-belt", "accessories", 3, "Leather and woven belts."),
            Child("Bag", "accessories-bag", "accessories", 4, "Totes, slings and showroom bags.")
        );
        await db.SaveChangesAsync();
    }

    private static async Task SeedProductsAsync(AppDbContext db)
    {
        if (await db.Products.AnyAsync()) return;

        var cats = await db.Categories.ToDictionaryAsync(c => c.Slug);
        var now = DateTime.UtcNow;

        Product P(string name, string slug, string cat, string desc, string brand, string fabric,
            decimal price, decimal? discount, string image, bool featured, params ProductVariant[] variants)
        {
            var product = new Product
            {
                Name = name,
                Slug = slug,
                CategoryId = cats.TryGetValue(cat, out var c) ? c.Id : null,
                Description = desc,
                Brand = brand,
                Fabric = fabric,
                SearchKeywords = DefaultKeywords(cat),
                BasePrice = price,
                DiscountPrice = discount,
                ImageUrl = image,
                IsFeatured = featured,
                IsActive = true,
                CreatedAt = now
            };
            foreach (var v in variants) product.Variants.Add(v);
            return product;
        }

        db.Products.AddRange(
            P("Premium Cotton Panjabi", "premium-cotton-panjabi", "mens-panjabi",
                "Hand-finished cotton panjabi with a clean silhouette for festive and formal occasions.",
                "Clothique Signature", "100% Cotton", 1450, 1290, "/images/cotton-panjabi.svg", true,
                new ProductVariant { Sku = "CS-PNJ-NV-M", Size = "M", Color = "Navy", Price = 1290, StockQuantity = 24 },
                new ProductVariant { Sku = "CS-PNJ-NV-L", Size = "L", Color = "Navy", Price = 1290, StockQuantity = 18 },
                new ProductVariant { Sku = "CS-PNJ-WH-M", Size = "M", Color = "White", Price = 1290, StockQuantity = 12 },
                new ProductVariant { Sku = "CS-PNJ-WH-L", Size = "L", Color = "White", Price = 1290, StockQuantity = 8 }),

            P("Classic Formal Shirt", "classic-formal-shirt", "mens-shirt",
                "Crisp office-ready shirt in a soft breathable weave with a tailored collar.",
                "Clothique Studio", "Cotton Blend", 1250, null, "/images/formal-shirt.svg", true,
                new ProductVariant { Sku = "CS-SHT-WH-M", Size = "M", Color = "White", Price = 1250, StockQuantity = 20 },
                new ProductVariant { Sku = "CS-SHT-WH-L", Size = "L", Color = "White", Price = 1250, StockQuantity = 15 },
                new ProductVariant { Sku = "CS-SHT-SK-L", Size = "L", Color = "Sky", Price = 1250, StockQuantity = 10 }),

            P("Slim Fit Denim Pant", "slim-fit-denim-pant", "mens-pant",
                "Durable stretch denim with a modern slim fit and everyday comfort.",
                "Denim House", "Stretch Denim", 1650, 1490, "/images/denim-pant.svg", false,
                new ProductVariant { Sku = "CS-DNM-BK-30", Size = "30", Color = "Black", Price = 1490, StockQuantity = 14 },
                new ProductVariant { Sku = "CS-DNM-BK-32", Size = "32", Color = "Black", Price = 1490, StockQuantity = 16 },
                new ProductVariant { Sku = "CS-DNM-IN-32", Size = "32", Color = "Indigo", Price = 1490, StockQuantity = 9 }),

            P("Printed Kurti", "printed-kurti", "womens-kurti",
                "Lightweight printed kurti with a relaxed drape for everyday styling.",
                "Clothique Everyday", "Rayon", 1100, 950, "/images/printed-kurti.svg", true,
                new ProductVariant { Sku = "CS-KRT-RD-M", Size = "M", Color = "Red", Price = 950, StockQuantity = 18 },
                new ProductVariant { Sku = "CS-KRT-RD-L", Size = "L", Color = "Red", Price = 950, StockQuantity = 11 },
                new ProductVariant { Sku = "CS-KRT-TL-M", Size = "M", Color = "Teal", Price = 950, StockQuantity = 7 }),

            P("Handloom Saree", "handloom-saree", "womens-saree",
                "Traditional handloom saree with a rich border and soft fall.",
                "Weavers of Bengal", "Handloom Cotton", 2450, null, "/images/handloom-saree.svg", true,
                new ProductVariant { Sku = "CS-SRE-MR", Size = "Free", Color = "Maroon", Price = 2450, StockQuantity = 9 },
                new ProductVariant { Sku = "CS-SRE-GD", Size = "Free", Color = "Gold", Price = 2450, StockQuantity = 5 }),

            P("Casual T-Shirt", "casual-t-shirt", "mens-t-shirt",
                "Soft cotton tee with a clean cut for daily wear.",
                "Clothique Basics", "100% Cotton", 650, 550, "/images/casual-tshirt.svg", false,
                new ProductVariant { Sku = "CS-TEE-GR-M", Size = "M", Color = "Green", Price = 550, StockQuantity = 30 },
                new ProductVariant { Sku = "CS-TEE-GR-L", Size = "L", Color = "Green", Price = 550, StockQuantity = 26 },
                new ProductVariant { Sku = "CS-TEE-BK-L", Size = "L", Color = "Black", Price = 550, StockQuantity = 22 }),

            P("Kids Cotton Frock", "kids-cotton-frock", "kids-frock",
                "Playful cotton frock in a soft breathable fabric for all-day comfort.",
                "Little Clothique", "Soft Cotton", 890, 790, "/images/kids-frock.svg", false,
                new ProductVariant { Sku = "CS-FRK-PK-2T", Size = "2-3Y", Color = "Pink", Price = 790, StockQuantity = 12 },
                new ProductVariant { Sku = "CS-FRK-YL-4T", Size = "4-5Y", Color = "Yellow", Price = 790, StockQuantity = 8 }),

            P("Embroidered Shawl", "embroidered-shawl", "accessories-shawl",
                "Finely embroidered shawl that adds a warm finishing touch to any outfit.",
                "Clothique Atelier", "Wool Blend", 1350, null, "/images/embroidered-shawl.svg", true,
                new ProductVariant { Sku = "CS-SHW-BG", Size = "Free", Color = "Beige", Price = 1350, StockQuantity = 15 },
                new ProductVariant { Sku = "CS-SHW-CH", Size = "Free", Color = "Charcoal", Price = 1350, StockQuantity = 3 }),

            P("Signature Polo Shirt", "signature-polo-shirt", "mens-polo",
                "Smart-casual pique polo with a clean collar and breathable finish.",
                "Clothique Studio", "Pique Cotton", 1150, null, "/images/casual-tshirt.svg", false,
                new ProductVariant { Sku = "CS-POL-NV-M", Size = "M", Color = "Navy", Price = 1150, StockQuantity = 18 },
                new ProductVariant { Sku = "CS-POL-NV-L", Size = "L", Color = "Navy", Price = 1150, StockQuantity = 12 },
                new ProductVariant { Sku = "CS-POL-WH-L", Size = "L", Color = "White", Price = 1150, StockQuantity = 9 }),

            P("Women's Three Piece Set", "womens-three-piece-set", "womens-three-piece",
                "Coordinated three-piece set in a soft drape with delicate embroidery.",
                "Clothique Everyday", "Cotton Silk", 2850, 2590, "/images/printed-kurti.svg", true,
                new ProductVariant { Sku = "CS-3PC-TL-M", Size = "M", Color = "Teal", Price = 2590, StockQuantity = 10 },
                new ProductVariant { Sku = "CS-3PC-TL-L", Size = "L", Color = "Teal", Price = 2590, StockQuantity = 7 }),

            P("Summer Day Dress", "summer-day-dress", "womens-dress",
                "Lightweight day dress with a relaxed silhouette for warm afternoons.",
                "Clothique Everyday", "Viscose", 1750, null, "/images/printed-kurti.svg", false,
                new ProductVariant { Sku = "CS-DRS-SG-M", Size = "M", Color = "Sage", Price = 1750, StockQuantity = 8 },
                new ProductVariant { Sku = "CS-DRS-SG-L", Size = "L", Color = "Sage", Price = 1750, StockQuantity = 5 }),

            P("Kids Cotton T-Shirt", "kids-cotton-t-shirt", "kids-t-shirt",
                "Soft cotton tee that keeps little ones comfortable all day.",
                "Little Clothique", "Soft Cotton", 450, 390, "/images/kids-frock.svg", false,
                new ProductVariant { Sku = "CS-KTS-BL-2T", Size = "2-3Y", Color = "Blue", Price = 390, StockQuantity = 20 },
                new ProductVariant { Sku = "CS-KTS-BL-4T", Size = "4-5Y", Color = "Blue", Price = 390, StockQuantity = 16 }),

            P("Kids Chino Pant", "kids-chino-pant", "kids-pant",
                "Easy-wear chino pant with a soft waistband for everyday play.",
                "Little Clothique", "Cotton Twill", 690, null, "/images/kids-frock.svg", false,
                new ProductVariant { Sku = "CS-KPN-BG-3T", Size = "3-4Y", Color = "Beige", Price = 690, StockQuantity = 11 },
                new ProductVariant { Sku = "CS-KPN-NV-5T", Size = "5-6Y", Color = "Navy", Price = 690, StockQuantity = 9 }),

            P("Leather Belt", "leather-belt", "accessories-belt",
                "Full-grain leather belt with a brushed metal buckle and clean edge.",
                "Clothique Atelier", "Genuine Leather", 850, null, "/images/embroidered-shawl.svg", false,
                new ProductVariant { Sku = "CS-BLT-BR-32", Size = "32", Color = "Brown", Price = 850, StockQuantity = 14 },
                new ProductVariant { Sku = "CS-BLT-BK-34", Size = "34", Color = "Black", Price = 850, StockQuantity = 12 }),

            P("Silk Blend Scarf", "silk-blend-scarf", "accessories-scarf",
                "Feather-light scarf with a subtle sheen for everyday layering.",
                "Clothique Atelier", "Silk Blend", 950, null, "/images/embroidered-shawl.svg", false,
                new ProductVariant { Sku = "CS-SCF-IV", Size = "Free", Color = "Ivory", Price = 950, StockQuantity = 10 },
                new ProductVariant { Sku = "CS-SCF-CH", Size = "Free", Color = "Charcoal", Price = 950, StockQuantity = 6 }),

            P("Canvas Tote Bag", "canvas-tote-bag", "accessories-bag",
                "Roomy canvas tote with leather handles for showroom days and travel.",
                "Clothique Atelier", "Heavy Canvas", 1250, 1090, "/images/embroidered-shawl.svg", false,
                new ProductVariant { Sku = "CS-BAG-NT", Size = "Free", Color = "Natural", Price = 1090, StockQuantity = 13 },
                new ProductVariant { Sku = "CS-BAG-BK", Size = "Free", Color = "Black", Price = 1090, StockQuantity = 8 })
        );

        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Alternate spellings and synonyms used by the typo tolerant storefront search.
    /// Owners can still override them per product from the admin panel.
    /// </summary>
    private static string DefaultKeywords(string categorySlug) => categorySlug switch
    {
        "mens-panjabi" => "panjabi, punjabi, panjabee, panjab, পাঞ্জাবি, পাঞ্জাবী, kurta, festive",
        "mens-shirt" => "shirt, shart, formal, শার্ট, office",
        "mens-pant" => "pant, pants, trouser, trousers, denim, jeans, প্যান্ট, জিন্স",
        "mens-t-shirt" => "t-shirt, tshirt, tee, t shirt, টি-শার্ট",
        "mens-polo" => "polo, collar, t-shirt, tshirt, tee",
        "mens-jacket" => "jacket, jaket, jakit, coat, জ্যাকেট",
        "womens-kurti" => "kurti, kurtee, kurtis, কুর্তি, kurta",
        "womens-saree" => "saree, sharee, sari, shari, শাড়ি, শাড়ী, jamdani",
        "womens-three-piece" => "three piece, threepiece, three-piece, set, suit, থ্রি পিস",
        "womens-dress" => "dress, frock, gown, ড্রেস",
        "kids-frock" => "frock, dress, kids, children, baby, শিশু",
        "kids-t-shirt" => "t-shirt, tshirt, tee, kids, children, baby",
        "kids-pant" => "pant, pants, chino, trouser, kids, children",
        "accessories-shawl" => "shawl, shal, scarf, skarf, wrap, শাল, স্কার্ফ",
        "accessories-scarf" => "scarf, skarf, shawl, wrap, স্কার্ফ",
        "accessories-belt" => "belt, বেল্ট, leather",
        "accessories-bag" => "bag, tote, ব্যাগ, handbag",
        _ => ""
    };

    private static async Task SeedCustomersAsync(AppDbContext db)
    {
        if (await db.Customers.AnyAsync()) return;

        db.Customers.AddRange(
            new Customer
            {
                FullName = "Rahim Uddin",
                Phone = "01711000001",
                Email = "rahim@example.com",
                Address = "House 12, Road 4, Dhanmondi",
                City = "Dhaka",
                CreatedAt = DateTime.UtcNow.AddDays(-12)
            },
            new Customer
            {
                FullName = "Karim Ahmed",
                Phone = "01822000002",
                Email = "karim@example.com",
                Address = "House 45, Road 9, Uttara",
                City = "Dhaka",
                CreatedAt = DateTime.UtcNow.AddDays(-8)
            },
            new Customer
            {
                FullName = "Nusrat Jahan",
                Phone = "01933000003",
                Email = "nusrat@example.com",
                Address = "Flat 5B, Gulshan Avenue",
                City = "Dhaka",
                CreatedAt = DateTime.UtcNow.AddDays(-4)
            });
        await db.SaveChangesAsync();
    }

    private static async Task SeedOrdersAsync(AppDbContext db)
    {
        var variants = await db.ProductVariants.Include(x => x.Product).ToDictionaryAsync(x => x.Sku);
        var customers = await db.Customers.ToDictionaryAsync(c => c.Phone);
        if (variants.Count == 0 || customers.Count == 0) return;

        var now = DateTime.UtcNow;

        Order MakeOrder(string number, string phone, OrderChannel channel, OrderStatus status, DateTime created,
            decimal delivery, decimal discount, params (string Sku, int Qty)[] lines)
        {
            var order = new Order
            {
                OrderNumber = number,
                CustomerId = customers[phone].Id,
                Channel = channel,
                Status = status,
                CreatedAt = created,
                DeliveryCharge = delivery,
                Discount = discount,
                ContactName = customers[phone].FullName,
                ContactPhone = customers[phone].Phone,
                DeliveryAddress = customers[phone].Address,
                City = customers[phone].City,
                HandledBy = channel == OrderChannel.Counter ? "cashier" : "online"
            };

            foreach (var (sku, qty) in lines)
            {
                if (!variants.TryGetValue(sku, out var v)) continue;
                order.Items.Add(new OrderItem
                {
                    ProductVariantId = v.Id,
                    ProductName = v.Product?.Name ?? "",
                    Sku = v.Sku,
                    Options = $"{v.Size} / {v.Color}",
                    ImageUrl = v.Product?.ImageUrl ?? "",
                    UnitPrice = v.Price,
                    Quantity = qty
                });
            }

            order.Subtotal = order.Items.Sum(i => i.LineTotal);
            order.TotalAmount = Math.Max(0, order.Subtotal + delivery - discount);
            return order;
        }

        var o1 = MakeOrder("CS-SEED-0001", "01711000001", OrderChannel.Online, OrderStatus.Delivered, now.AddDays(-5), 60, 0,
            ("CS-PNJ-NV-M", 1), ("CS-TEE-GR-L", 2));
        o1.Payments.Add(new Payment { Amount = o1.TotalAmount, Method = PaymentMethod.Cash, PaidAt = now.AddDays(-4), CollectedBy = "admin", Note = "Paid on delivery." });

        var o2 = MakeOrder("CS-SEED-0002", "01822000002", OrderChannel.Online, OrderStatus.Packed, now.AddDays(-1), 80, 100,
            ("CS-SHT-WH-L", 2), ("CS-DNM-BK-32", 1));
        o2.Payments.Add(new Payment { Amount = 500, Method = PaymentMethod.MobileBanking, PaidAt = now.AddDays(-1), CollectedBy = "manager", Reference = "BKASH-8842", Note = "Advance payment." });

        var o3 = MakeOrder("CS-SEED-0003", "01933000003", OrderChannel.Counter, OrderStatus.Confirmed, now.AddHours(-6), 0, 50,
            ("CS-KRT-RD-M", 1), ("CS-SHW-BG", 1));
        o3.Payments.Add(new Payment { Amount = o3.TotalAmount, Method = PaymentMethod.Card, PaidAt = now.AddHours(-6), CollectedBy = "cashier", Reference = "POS-2291", Note = "Paid at showroom counter." });

        var o4 = MakeOrder("CS-SEED-0004", "01711000001", OrderChannel.Online, OrderStatus.Pending, now.AddHours(-2), 60, 0,
            ("CS-SRE-MR", 1));
        o4.Payments.Add(new Payment { Amount = 1000, Method = PaymentMethod.MobileBanking, PaidAt = now.AddHours(-2), CollectedBy = "manager", Reference = "NAGAD-3310", Note = "Partial advance." });

        db.Orders.AddRange(o1, o2, o3, o4);
        await db.SaveChangesAsync();
    }

    private static async Task SeedChatAsync(AppDbContext db)
    {
        if (await db.ChatConversations.AnyAsync()) return;

        var now = DateTime.UtcNow;

        var nusrat = new ChatConversation
        {
            VisitorKey = "seed-visitor-nusrat",
            CustomerName = "Nusrat Jahan",
            CreatedAt = now.AddMinutes(-45),
            LastMessageAt = now.AddMinutes(-20),
            StaffUnread = 1
        };
        nusrat.Messages.Add(new ChatMessage { FromStaff = false, AuthorName = "Nusrat Jahan", Body = "Hi, is the Handloom Saree available in maroon?", CreatedAt = now.AddMinutes(-45) });
        nusrat.Messages.Add(new ChatMessage { FromStaff = true, AuthorName = "Showroom team", Body = "Yes, maroon is in stock. Would you like us to reserve one for you?", CreatedAt = now.AddMinutes(-38) });
        nusrat.Messages.Add(new ChatMessage { FromStaff = false, AuthorName = "Nusrat Jahan", Body = "Yes please, I'll visit the showroom tomorrow afternoon.", CreatedAt = now.AddMinutes(-20) });

        var tanvir = new ChatConversation
        {
            VisitorKey = "seed-visitor-tanvir",
            CustomerName = "Tanvir Hasan",
            CreatedAt = now.AddHours(-2),
            LastMessageAt = now.AddMinutes(-90),
            CustomerUnread = 1
        };
        tanvir.Messages.Add(new ChatMessage { FromStaff = false, AuthorName = "Tanvir Hasan", Body = "What size panjabi should I take for a 40 chest?", CreatedAt = now.AddHours(-2) });
        tanvir.Messages.Add(new ChatMessage { FromStaff = true, AuthorName = "Showroom team", Body = "We recommend L for a comfortable fit. M is slim.", CreatedAt = now.AddMinutes(-110) });
        tanvir.Messages.Add(new ChatMessage { FromStaff = false, AuthorName = "Tanvir Hasan", Body = "Thanks!", CreatedAt = now.AddMinutes(-100) });
        tanvir.Messages.Add(new ChatMessage { FromStaff = true, AuthorName = "Showroom team", Body = "You're welcome. We can hold an L for you until Friday.", CreatedAt = now.AddMinutes(-90) });

        db.ChatConversations.AddRange(nusrat, tanvir);
        await db.SaveChangesAsync();
    }

    private static async Task SeedSuppliersAsync(AppDbContext db)
    {
        if (await db.Suppliers.AnyAsync()) return;

        db.Suppliers.AddRange(
            new Supplier
            {
                Name = "Karim Uddin",
                CompanyName = "Bengal Textiles & Looms",
                Phone = "01712000101",
                Email = "sales@bengaltextiles.local",
                Address = "Islampur Wholesale Market, Dhaka",
                Notes = "Cotton panjabi, shirts and handloom fabrics.",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            },
            new Supplier
            {
                Name = "Salma Begum",
                CompanyName = "Dhaka Apparel Sourcing",
                Phone = "01812000202",
                Email = "orders@dhakaapparel.local",
                Address = "Mirpur 10 Garment Hub, Dhaka",
                Notes = "Kurti, denim, tees and seasonal sets.",
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            }
        );
        await db.SaveChangesAsync();
    }
}
