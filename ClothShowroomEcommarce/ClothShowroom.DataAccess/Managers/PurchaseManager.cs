using Microsoft.EntityFrameworkCore;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.DataAccess.Search;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;

namespace ClothShowroom.DataAccess.Managers;

public class PurchaseManager : IPurchaseManager
{
    private readonly AppDbContext _db;
    private readonly ProductCatalogCache _catalog;

    public PurchaseManager(AppDbContext db, ProductCatalogCache catalog)
    {
        _db = db;
        _catalog = catalog;
    }

    public async Task<(Purchase? Purchase, string? Error)> CreateAsync(CreatePurchaseRequest request)
    {
        if (request.SupplierId <= 0) return (null, "Please select a supplier.");
        if (request.Lines.Count == 0) return (null, "Add at least one item to purchase.");
        if (request.Lines.Any(l => l.Quantity <= 0)) return (null, "All quantities must be greater than zero.");
        if (request.Lines.Any(l => l.UnitCost < 0)) return (null, "Unit cost cannot be negative.");
        if (request.Discount < 0 || request.OtherCost < 0 || request.PaidAmount < 0)
            return (null, "Amounts cannot be negative.");

        var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.Id == request.SupplierId);
        if (supplier is null) return (null, "Selected supplier was not found.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var productIds = request.Lines.Select(l => l.ProductId).Distinct().ToList();
            var products = await _db.Products
                .Include(p => p.Variants)
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id);

            if (products.Count != productIds.Count)
                return (null, "One or more selected products no longer exist.");

            var purchaseNumber = await NextPurchaseNumberAsync();
            var purchaseDate = request.PurchaseDate == default ? DateTime.UtcNow : request.PurchaseDate;

            var purchase = new Purchase
            {
                PurchaseNumber = purchaseNumber,
                SupplierId = supplier.Id,
                PurchaseDate = purchaseDate,
                InvoiceNumber = (request.InvoiceNumber ?? "").Trim(),
                Discount = request.Discount,
                OtherCost = request.OtherCost,
                Note = (request.Note ?? "").Trim(),
                PurchasedBy = (request.PurchasedBy ?? "").Trim(),
                CreatedAt = DateTime.UtcNow
            };

            decimal subtotal = 0;
            var movements = new List<StockMovement>();

            foreach (var line in request.Lines)
            {
                var product = products[line.ProductId];
                var size = (line.Size ?? "").Trim();
                var color = (line.Color ?? "").Trim();

                ProductVariant? variant = null;
                if (line.VariantId is > 0)
                {
                    variant = product.Variants.FirstOrDefault(v => v.Id == line.VariantId.Value);
                    if (variant is null)
                        return (null, $"Selected variant not found for {product.Name}.");
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(color) && string.IsNullOrWhiteSpace(size))
                        return (null, $"Please specify Size and Color for {product.Name}.");

                    variant = product.Variants.FirstOrDefault(v =>
                        string.Equals(v.Size.Trim(), size, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(v.Color.Trim(), color, StringComparison.OrdinalIgnoreCase));
                }

                if (variant is null)
                {
                    var sellingPrice = line.SellingPrice is > 0 ? line.SellingPrice.Value : product.EffectivePrice;
                    if (sellingPrice <= 0) sellingPrice = Math.Max(1, line.UnitCost);

                    var sku = await BuildUniqueSkuAsync(product.Slug, size, color);
                    variant = new ProductVariant
                    {
                        ProductId = product.Id,
                        Size = string.IsNullOrWhiteSpace(size) ? "Free" : size,
                        Color = string.IsNullOrWhiteSpace(color) ? "Standard" : color,
                        Sku = sku,
                        Price = sellingPrice,
                        StockQuantity = 0,
                        LowStockThreshold = 5,
                        IsActive = true
                    };
                    product.Variants.Add(variant);
                    _db.ProductVariants.Add(variant);
                    await _db.SaveChangesAsync();
                }

                variant.StockQuantity += line.Quantity;
                variant.IsActive = true;

                purchase.Items.Add(new PurchaseItem
                {
                    ProductId = product.Id,
                    ProductVariantId = variant.Id,
                    ProductName = product.Name,
                    Sku = variant.Sku,
                    Size = variant.Size,
                    Color = variant.Color,
                    Quantity = line.Quantity,
                    UnitCost = line.UnitCost
                });

                subtotal += line.Quantity * line.UnitCost;

                movements.Add(new StockMovement
                {
                    ProductId = product.Id,
                    ProductVariantId = variant.Id,
                    ProductName = product.Name,
                    Sku = variant.Sku,
                    Size = variant.Size,
                    Color = variant.Color,
                    MovementType = StockMovementType.Purchase,
                    QuantityChange = line.Quantity,
                    StockAfter = variant.StockQuantity,
                    UnitAmount = line.UnitCost,
                    ReferenceNumber = purchaseNumber,
                    PartyName = string.IsNullOrWhiteSpace(supplier.CompanyName)
                        ? supplier.Name
                        : $"{supplier.Name} ({supplier.CompanyName})",
                    Note = string.IsNullOrWhiteSpace(request.InvoiceNumber)
                        ? "Supplier purchase"
                        : $"Bill #{request.InvoiceNumber.Trim()}",
                    PerformedBy = purchase.PurchasedBy,
                    CreatedAt = DateTime.UtcNow
                });
            }

            purchase.Subtotal = subtotal;
            purchase.TotalAmount = Math.Max(0, subtotal + purchase.OtherCost - purchase.Discount);

            if (request.PaidAmount > purchase.TotalAmount)
                return (null, "Paid amount cannot exceed total purchase amount.");

            if (request.PaidAmount > 0)
            {
                purchase.Payments.Add(new SupplierPayment
                {
                    Amount = request.PaidAmount,
                    Method = request.PaymentMethod,
                    PaidAt = DateTime.UtcNow,
                    PaidBy = purchase.PurchasedBy,
                    Reference = (request.PaymentReference ?? "").Trim(),
                    Note = "Initial purchase payment"
                });
            }

            _db.Purchases.Add(purchase);
            _db.StockMovements.AddRange(movements);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            _catalog.Invalidate();
            return (purchase, null);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync();
            return (null, "Purchase could not be saved. Please try again.");
        }
    }

    public Task<List<Purchase>> GetAllAsync(int? supplierId = null, string? search = null)
    {
        var q = _db.Purchases
            .Include(p => p.Supplier)
            .Include(p => p.Items)
            .Include(p => p.Payments)
            .AsNoTracking()
            .AsQueryable();

        if (supplierId is > 0)
            q = q.Where(p => p.SupplierId == supplierId.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(p =>
                p.PurchaseNumber.Contains(term) ||
                p.InvoiceNumber.Contains(term) ||
                (p.Supplier != null && (p.Supplier.Name.Contains(term) || p.Supplier.CompanyName.Contains(term))) ||
                p.Items.Any(i => i.ProductName.Contains(term) || i.Color.Contains(term) || i.Size.Contains(term) || i.Sku.Contains(term)));
        }

        return q.OrderByDescending(p => p.PurchaseDate).ThenByDescending(p => p.Id).ToListAsync();
    }

    public Task<Purchase?> GetAsync(int id) =>
        _db.Purchases
            .Include(p => p.Supplier)
            .Include(p => p.Items)
            .Include(p => p.Payments)
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id);

    public async Task<(bool Ok, string? Error)> RecordPaymentAsync(
        int purchaseId, decimal amount, PaymentMethod method, string paidBy, string reference, string note)
    {
        if (amount <= 0) return (false, "Amount must be positive.");
        var purchase = await _db.Purchases.Include(p => p.Payments).FirstOrDefaultAsync(p => p.Id == purchaseId);
        if (purchase is null) return (false, "Purchase not found.");

        var paid = purchase.Payments.Sum(p => p.Amount);
        if (paid + amount > purchase.TotalAmount)
            return (false, "Payment exceeds the purchase total.");

        _db.SupplierPayments.Add(new SupplierPayment
        {
            PurchaseId = purchaseId,
            Amount = amount,
            Method = method,
            PaidAt = DateTime.UtcNow,
            PaidBy = paidBy ?? "",
            Reference = reference ?? "",
            Note = note ?? ""
        });

        await _db.SaveChangesAsync();
        return (true, null);
    }

    public Task<List<StockMovement>> GetStockMovementsAsync(
        int? productId = null, int? variantId = null, StockMovementType? type = null, string? search = null, int take = 250)
    {
        var q = _db.StockMovements.AsNoTracking().AsQueryable();

        if (productId is > 0) q = q.Where(m => m.ProductId == productId.Value);
        if (variantId is > 0) q = q.Where(m => m.ProductVariantId == variantId.Value);
        if (type.HasValue) q = q.Where(m => m.MovementType == type.Value);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(m =>
                m.ProductName.Contains(term) ||
                m.Color.Contains(term) ||
                m.Size.Contains(term) ||
                m.Sku.Contains(term) ||
                m.ReferenceNumber.Contains(term) ||
                m.PartyName.Contains(term));
        }

        return q.OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(take).ToListAsync();
    }

    private async Task<string> BuildUniqueSkuAsync(string slug, string size, string color)
    {
        var basePart = string.Join('-', new[] { slug, color, size }
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim().Replace(' ', '-').ToUpperInvariant()));
        if (basePart.Length > 70) basePart = basePart[..70];

        var candidate = basePart;
        var i = 1;
        while (await _db.ProductVariants.AnyAsync(v => v.Sku == candidate))
            candidate = $"{basePart}-{++i}";
        return candidate;
    }

    private async Task<string> NextPurchaseNumberAsync()
    {
        var today = DateTime.UtcNow.Date;
        var tomorrow = today.AddDays(1);
        var count = await _db.Purchases.CountAsync(p => p.CreatedAt >= today && p.CreatedAt < tomorrow);
        var prefix = $"PO-{today:yyyyMMdd}";
        var candidate = $"{prefix}-{(count + 1):D4}";
        var guard = 0;
        while (await _db.Purchases.AnyAsync(p => p.PurchaseNumber == candidate) && guard++ < 100)
            candidate = $"{prefix}-{(count + 1 + guard):D4}";
        return candidate;
    }
}
