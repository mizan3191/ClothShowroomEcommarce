using Microsoft.EntityFrameworkCore;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;

namespace ClothShowroom.DataAccess.Managers;

public class OrderManager : IOrderManager
{
    private readonly AppDbContext _db;
    public OrderManager(AppDbContext db) => _db = db;

    public async Task<(Order? Order, string? Error)> CreateAsync(int customerId, List<(int VariantId, int Quantity)> lines, string collectedBy)
    {
        if (lines.Count == 0) return (null, "Cart empty.");
        var customer = await _db.Customers.FindAsync(customerId);
        if (customer is null) return (null, "Customer not found.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var order = new Order { CustomerId = customerId, Status = OrderStatus.Pending };
            decimal total = 0;
            foreach (var (variantId, qty) in lines)
            {
                if (qty <= 0) return (null, "Invalid quantity.");
                var v = await _db.ProductVariants.Include(x => x.Product).FirstOrDefaultAsync(x => x.Id == variantId);
                if (v is null) return (null, "Variant not found.");
                if (v.StockQuantity < qty) return (null, $"Insufficient stock for {v.Product?.Name}.");
                var updated = await _db.ProductVariants.Where(x => x.Id == variantId && x.StockQuantity >= qty)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.StockQuantity, x => x.StockQuantity - qty));
                if (updated != 1) return (null, "Stock changed. Please review cart.");
                var item = new OrderItem
                {
                    ProductVariantId = variantId,
                    ProductName = v.Product?.Name ?? "",
                    Sku = v.Sku,
                    Options = $"{v.Size} / {v.Color}",
                    UnitPrice = v.Price,
                    Quantity = qty
                };
                order.Items.Add(item);
                total += item.LineTotal;
            }
            order.TotalAmount = total;
            _db.Orders.Add(order);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return (order, null);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync();
            return (null, "Order could not be completed.");
        }
    }

    public Task<List<Order>> GetAllAsync() =>
        _db.Orders.Include(o => o.Customer).Include(o => o.Items).Include(o => o.Payments)
            .AsNoTracking().OrderByDescending(o => o.CreatedAt).ToListAsync();

    public Task<Order?> GetAsync(int id) =>
        _db.Orders.Include(o => o.Customer).Include(o => o.Items).Include(o => o.Payments)
            .AsNoTracking().FirstOrDefaultAsync(o => o.Id == id);

    public async Task<(bool Ok, string? Error)> CollectPaymentAsync(int orderId, decimal amount, PaymentMethod method, string collectedBy, string note)
    {
        if (amount <= 0) return (false, "Amount must be positive.");
        var order = await _db.Orders.Include(o => o.Payments).FirstOrDefaultAsync(o => o.Id == orderId);
        if (order is null) return (false, "Order not found.");
        var paid = order.Payments.Sum(p => p.Amount);
        if (paid + amount > order.TotalAmount) return (false, "Payment exceeds total.");
        _db.Payments.Add(new Payment { OrderId = orderId, Amount = amount, Method = method, CollectedBy = collectedBy, Note = note });
        if (paid + amount >= order.TotalAmount) order.Status = OrderStatus.Paid;
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> UpdateStatusAsync(int orderId, OrderStatus status)
    {
        var order = await _db.Orders.FindAsync(orderId);
        if (order is null) return (false, "Order not found.");
        order.Status = status;
        await _db.SaveChangesAsync();
        return (true, null);
    }
}
