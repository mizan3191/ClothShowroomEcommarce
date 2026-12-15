using Microsoft.EntityFrameworkCore;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.DataAccess.Search;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;

namespace ClothShowroom.DataAccess.Managers;

public class OrderManager : IOrderManager
{
    private readonly AppDbContext _db;
    private readonly ProductCatalogCache _catalog;
    private readonly INotificationManager _notifications;

    public OrderManager(AppDbContext db, ProductCatalogCache catalog, INotificationManager notifications)
    {
        _db = db;
        _catalog = catalog;
        _notifications = notifications;
    }

    public async Task<(Order? Order, string? Error)> PlaceAsync(PlaceOrderRequest request)
    {
        if (request.Lines.Count == 0) return (null, "Cart is empty.");
        if (request.Lines.Any(l => l.Quantity <= 0)) return (null, "Invalid quantity.");

        var onlinePayment = request.PaymentMethod is PaymentMethod.Bkash or PaymentMethod.Nagad;
        if (onlinePayment && !request.UsePaymentGateway)
        {
            if (string.IsNullOrWhiteSpace(request.PaymentReference))
                return (null, "Please enter the transaction ID from your bKash/Nagad payment.");
            if (string.IsNullOrWhiteSpace(request.PaymentSender))
                return (null, "Please enter the mobile number you paid from.");
        }

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var variantIds = request.Lines.Select(l => l.VariantId).Distinct().ToList();
            var variants = await _db.ProductVariants
                .Include(v => v.Product)
                .Where(v => variantIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id);

            if (variants.Count != variantIds.Count) return (null, "One or more items are no longer available.");

            var customer = await ResolveCustomerAsync(request);
            if (customer is null) return (null, "Customer details are required.");

            var order = new Order
            {
                OrderNumber = await NextOrderNumberAsync(),
                CustomerId = customer.Id,
                Channel = request.Channel,
                Status = OrderStatus.Pending,
                CreatedAt = DateTime.UtcNow,
                ContactName = request.CustomerName.Trim(),
                ContactPhone = request.Phone.Trim(),
                DeliveryAddress = request.Address.Trim(),
                City = request.City.Trim(),
                Area = request.Area?.Trim() ?? "",
                Latitude = request.Latitude,
                Longitude = request.Longitude,
                IpAddress = request.IpAddress?.Trim() ?? "",
                VisitorKey = Truncate(request.VisitorKey?.Trim() ?? "", 80),
                Note = request.Note.Trim(),
                HandledBy = request.HandledBy.Trim(),
                DeliveryCharge = Math.Max(0, request.DeliveryCharge),
                Discount = Math.Max(0, request.Discount),
                RequestedPaymentMethod = request.PaymentMethod,
                PaymentSender = Truncate(request.PaymentSender?.Trim() ?? "", 40) ?? "",
                PaymentReference = Truncate(request.PaymentReference?.Trim() ?? "", 80) ?? "",
            };

            decimal subtotal = 0;
            var movements = new List<StockMovement>();
            foreach (var line in request.Lines)
            {
                var v = variants[line.VariantId];
                if (v.StockQuantity < line.Quantity)
                    return (null, $"Insufficient stock for {v.Product?.Name} ({v.Size}/{v.Color}).");

                var updated = await _db.ProductVariants
                    .Where(x => x.Id == v.Id && x.StockQuantity >= line.Quantity)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.StockQuantity, x => x.StockQuantity - line.Quantity));
                if (updated != 1) return (null, "Stock changed. Please review your cart.");

                var stockAfter = await _db.ProductVariants
                    .Where(x => x.Id == v.Id)
                    .Select(x => x.StockQuantity)
                    .FirstAsync();

                var item = new OrderItem
                {
                    ProductVariantId = v.Id,
                    ProductName = v.Product?.Name ?? "",
                    Sku = v.Sku,
                    Options = $"{v.Size} / {v.Color}".Trim(' ', '/'),
                    ImageUrl = v.Product?.ImageUrl ?? "",
                    UnitPrice = v.Price,
                    Quantity = line.Quantity
                };
                order.Items.Add(item);
                subtotal += item.LineTotal;

                movements.Add(new StockMovement
                {
                    ProductId = v.ProductId,
                    ProductVariantId = v.Id,
                    ProductName = v.Product?.Name ?? "",
                    Sku = v.Sku,
                    Size = v.Size,
                    Color = v.Color,
                    MovementType = StockMovementType.Sale,
                    QuantityChange = -line.Quantity,
                    StockAfter = stockAfter,
                    UnitAmount = v.Price,
                    ReferenceNumber = order.OrderNumber,
                    PartyName = order.ContactName,
                    Note = $"{order.Channel} sale",
                    PerformedBy = string.IsNullOrWhiteSpace(order.HandledBy) ? "Customer" : order.HandledBy,
                    CreatedAt = DateTime.UtcNow
                });
            }

            order.Subtotal = subtotal;
            order.TotalAmount = Math.Max(0, subtotal + order.DeliveryCharge - order.Discount);

            order.StatusEvents.Add(new OrderStatusEvent
            {
                Status = OrderStatus.Pending,
                Note = "Order placed",
                CreatedAt = order.CreatedAt
            });

            _db.Orders.Add(order);
            _db.StockMovements.AddRange(movements);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            _catalog.Invalidate();

            try
            {
                var label = order.OrderNumber ?? ($"#{order.Id}");
                await _notifications.AddForStaffAsync(
                    kind: "order",
                    title: "New order placed",
                    message: $"{label} • {order.ContactName} • ৳{order.TotalAmount:N0}",
                    url: $"/admin/order/{order.Id}",
                    orderId: order.Id);
            }
            catch { /* notification failure must not break order placement */ }

            return (order, null);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync();
            return (null, "Order could not be completed. Please try again.");
        }
    }

    public Task<List<Order>> GetAllAsync(OrderChannel? channel = null, OrderStatus? status = null, string? search = null, DateTime? fromUtc = null, DateTime? toUtcExclusive = null)
    {
        var q = _db.Orders
            .Include(o => o.Customer)
            .Include(o => o.Items)
            .Include(o => o.Payments)
            .AsNoTracking()
            .AsQueryable();

        if (channel.HasValue) q = q.Where(o => o.Channel == channel.Value);
        if (status.HasValue) q = q.Where(o => o.Status == status.Value);
        if (fromUtc.HasValue) q = q.Where(o => o.CreatedAt >= fromUtc.Value);
        if (toUtcExclusive.HasValue) q = q.Where(o => o.CreatedAt < toUtcExclusive.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(o =>
                o.OrderNumber.Contains(term) ||
                o.ContactName.Contains(term) ||
                o.ContactPhone.Contains(term) ||
                (o.Customer != null && o.Customer.FullName.Contains(term)));
        }

        return q.OrderByDescending(o => o.CreatedAt).ToListAsync();
    }

    public Task<Order?> GetAsync(int id) =>
        _db.Orders.Include(o => o.Customer).Include(o => o.Items).Include(o => o.Payments)
            .AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);

    public Task<List<Order>> GetForCustomerAsync(int customerId) =>
        _db.Orders
            .Include(o => o.Items)
            .Include(o => o.Payments)
            .Include(o => o.StatusEvents)
            .AsNoTracking()
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

    public Task<List<Order>> GetForTrackingAsync(string term)
    {
        term = (term ?? "").Trim();
        return _db.Orders
            .Include(o => o.Items)
            .Include(o => o.Payments)
            .Include(o => o.StatusEvents)
            .AsNoTracking()
            .Where(o =>
                o.OrderNumber.Contains(term) ||
                o.ContactName.Contains(term) ||
                o.ContactPhone.Contains(term))
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();
    }

    public async Task<(bool Ok, string? Error)> CollectPaymentAsync(
        int orderId, decimal amount, PaymentMethod method, string collectedBy, string reference, string note)
    {
        if (amount <= 0) return (false, "Amount must be positive.");
        var order = await _db.Orders.Include(o => o.Payments).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return (false, "Order not found.");

        var paid = order.Payments.Sum(p => p.Amount);
        if (paid + amount > order.TotalAmount) return (false, "Payment exceeds the order total.");

        _db.Payments.Add(new Payment
        {
            OrderId = orderId,
            Amount = amount,
            Method = method,
            PaidAt = DateTime.UtcNow,
            CollectedBy = collectedBy,
            Reference = reference ?? "",
            Note = note ?? ""
        });

        if (paid + amount >= order.TotalAmount && order.Status == OrderStatus.Pending)
        {
            order.Status = OrderStatus.Confirmed;
            order.UpdatedAt = DateTime.UtcNow;
            order.StatusEvents.Add(new OrderStatusEvent
            {
                Status = OrderStatus.Confirmed,
                Note = "Payment received",
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> SetGatewayPaymentIdAsync(int orderId, string gatewayPaymentId, string? payerReference = null)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return (false, "Order not found.");

        order.GatewayPaymentId = Truncate(gatewayPaymentId?.Trim() ?? "", 120) ?? "";
        if (!string.IsNullOrWhiteSpace(payerReference))
            order.PaymentSender = Truncate(payerReference.Trim(), 40) ?? order.PaymentSender;

        await _db.SaveChangesAsync();
        return (true, null);
    }

    public Task<Order?> GetByGatewayPaymentIdAsync(string gatewayPaymentId) =>
        _db.Orders.Include(o => o.Payments)
            .FirstOrDefaultAsync(o => o.GatewayPaymentId == gatewayPaymentId);

    public async Task<(bool Ok, string? Error)> ConfirmGatewayPaymentAsync(
        int orderId, PaymentMethod method, string transactionId, string gatewayName, string payerAccount = "")
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        var order = await _db.Orders.Include(o => o.Payments).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return (false, "Order not found.");

        var paid = order.Payments.Sum(p => p.Amount);
        var due = order.TotalAmount - paid;
        if (due <= 0) return (true, null); // already settled (idempotent callback)

        _db.Payments.Add(new Payment
        {
            OrderId = order.Id,
            Amount = due,
            Method = method,
            PaidAt = DateTime.UtcNow,
            CollectedBy = gatewayName,
            Reference = Truncate(transactionId?.Trim() ?? "", 100) ?? "",
            Note = $"Paid via {gatewayName}"
        });

        order.PaymentReference = Truncate(transactionId?.Trim() ?? "", 80) ?? order.PaymentReference;
        if (!string.IsNullOrWhiteSpace(payerAccount))
            order.PaymentSender = Truncate(payerAccount.Trim(), 40) ?? order.PaymentSender;

        if (order.Status == OrderStatus.Pending)
        {
            order.Status = OrderStatus.Confirmed;
            order.UpdatedAt = DateTime.UtcNow;
            order.StatusEvents.Add(new OrderStatusEvent
            {
                Status = OrderStatus.Confirmed,
                Note = "Payment received",
                CreatedAt = DateTime.UtcNow
            });
        }

        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> UpdateStatusAsync(int orderId, OrderStatus status)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();
        var order = await _db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return (false, "Order not found.");

        if (order.Status == status) return (true, null);

        var stockChanged = false;
        var cancelling = order.Status != OrderStatus.Cancelled && status == OrderStatus.Cancelled;
        var reopening = order.Status == OrderStatus.Cancelled && status != OrderStatus.Cancelled;

        if (cancelling || reopening)
        {
            var variantIds = order.Items.Select(i => i.ProductVariantId).Distinct().ToList();
            var variants = await _db.ProductVariants
                .Where(v => variantIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id);

            foreach (var item in order.Items)
            {
                if (!variants.TryGetValue(item.ProductVariantId, out var v)) continue;

                if (cancelling)
                {
                    await _db.ProductVariants
                        .Where(x => x.Id == v.Id)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.StockQuantity, x => x.StockQuantity + item.Quantity));

                    var stockAfter = await _db.ProductVariants.Where(x => x.Id == v.Id).Select(x => x.StockQuantity).FirstAsync();
                    _db.StockMovements.Add(new StockMovement
                    {
                        ProductId = v.ProductId,
                        ProductVariantId = v.Id,
                        ProductName = item.ProductName,
                        Sku = v.Sku,
                        Size = v.Size,
                        Color = v.Color,
                        MovementType = StockMovementType.OrderCancelled,
                        QuantityChange = item.Quantity,
                        StockAfter = stockAfter,
                        UnitAmount = item.UnitPrice,
                        ReferenceNumber = order.OrderNumber,
                        PartyName = order.ContactName,
                        Note = "Order cancelled Â· stock restored",
                        PerformedBy = "Staff",
                        CreatedAt = DateTime.UtcNow
                    });
                    stockChanged = true;
                }
                else if (reopening)
                {
                    var updated = await _db.ProductVariants
                        .Where(x => x.Id == v.Id && x.StockQuantity >= item.Quantity)
                        .ExecuteUpdateAsync(s => s.SetProperty(x => x.StockQuantity, x => x.StockQuantity - item.Quantity));
                    if (updated != 1)
                    {
                        await tx.RollbackAsync();
                        return (false, $"Insufficient stock to reopen order for {item.ProductName} ({item.Options}).");
                    }

                    var stockAfter = await _db.ProductVariants.Where(x => x.Id == v.Id).Select(x => x.StockQuantity).FirstAsync();
                    _db.StockMovements.Add(new StockMovement
                    {
                        ProductId = v.ProductId,
                        ProductVariantId = v.Id,
                        ProductName = item.ProductName,
                        Sku = v.Sku,
                        Size = v.Size,
                        Color = v.Color,
                        MovementType = StockMovementType.Sale,
                        QuantityChange = -item.Quantity,
                        StockAfter = stockAfter,
                        UnitAmount = item.UnitPrice,
                        ReferenceNumber = order.OrderNumber,
                        PartyName = order.ContactName,
                        Note = "Cancelled order reopened",
                        PerformedBy = "Staff",
                        CreatedAt = DateTime.UtcNow
                    });
                    stockChanged = true;
                }
            }
        }

        order.Status = status;
        order.UpdatedAt = DateTime.UtcNow;
        _db.OrderStatusEvents.Add(new OrderStatusEvent
        {
            OrderId = order.Id,
            Status = status,
            Note = status == OrderStatus.Cancelled ? "Order cancelled" : $"Status updated to {status}",
            CreatedAt = order.UpdatedAt.Value
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        if (stockChanged) _catalog.Invalidate();

        try
        {
            if (order.CustomerId is int cid && cid > 0)
            {
                var label = order.OrderNumber ?? $"#{order.Id}";
                await _notifications.AddForCustomerAsync(
                    customerId: cid,
                    kind: "order-status",
                    title: "Order status updated",
                    message: $"{label} is now {status}.",
                    url: $"/track?order={Uri.EscapeDataString(label)}",
                    orderId: order.Id);
            }
        }
        catch { /* notification failure must not break status update */ }

        return (true, null);
    }

    private async Task<Customer?> ResolveCustomerAsync(PlaceOrderRequest request)
    {
        if (request.CustomerId is > 0)
        {
            var existing = await _db.Customers.FindAsync(request.CustomerId.Value);
            if (existing is not null) return existing;
        }

        var phone = (request.Phone ?? "").Trim();
        if (string.IsNullOrWhiteSpace(request.CustomerName) && string.IsNullOrWhiteSpace(phone))
            return null;

        if (!string.IsNullOrWhiteSpace(phone))
        {
            var byPhone = await _db.Customers.FirstOrDefaultAsync(c => c.Phone == phone);
            if (byPhone is not null)
            {
                if (string.IsNullOrWhiteSpace(byPhone.FullName) && !string.IsNullOrWhiteSpace(request.CustomerName))
                    byPhone.FullName = request.CustomerName.Trim();
                if (!string.IsNullOrWhiteSpace(request.Address)) byPhone.Address = request.Address.Trim();
                if (!string.IsNullOrWhiteSpace(request.City)) byPhone.City = request.City.Trim();
                if (!string.IsNullOrWhiteSpace(request.Email)) byPhone.Email = request.Email.Trim();
                if (!string.IsNullOrWhiteSpace(request.Area)) byPhone.Area = request.Area.Trim();
                if (request.Latitude is not null)
                {
                    byPhone.Latitude = request.Latitude;
                    byPhone.Longitude = request.Longitude;
                }
                if (!string.IsNullOrWhiteSpace(request.IpAddress)) byPhone.IpAddress = request.IpAddress.Trim();
                return byPhone;
            }
        }

        var customer = new Customer
        {
            FullName = string.IsNullOrWhiteSpace(request.CustomerName) ? "Walk-in Customer" : request.CustomerName.Trim(),
            Phone = phone,
            Email = request.Email?.Trim() ?? "",
            Address = request.Address?.Trim() ?? "",
            City = request.City?.Trim() ?? "",
            Area = request.Area?.Trim() ?? "",
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            IpAddress = request.IpAddress?.Trim() ?? "",
            CreatedAt = DateTime.UtcNow
        };
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();
        return customer;
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private async Task<string> NextOrderNumberAsync()
    {
        var today = DateTime.UtcNow.Date;
        var tomorrow = today.AddDays(1);
        var count = await _db.Orders.CountAsync(o => o.CreatedAt >= today && o.CreatedAt < tomorrow);
        var prefix = $"CS-{today:yyyyMMdd}";
        var candidate = $"{prefix}-{(count + 1):D4}";
        var guard = 0;
        while (await _db.Orders.AnyAsync(o => o.OrderNumber == candidate) && guard++ < 100)
            candidate = $"{prefix}-{(count + 1 + guard):D4}";
        return candidate;
    }
}
