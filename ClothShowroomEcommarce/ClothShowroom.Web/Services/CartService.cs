using ClothShowroom.Domain.Entities;

namespace ClothShowroom.Web.Services;

public class CartService
{
    private readonly ShopperSession _shopper;
    private readonly StorefrontAnalytics _analytics;

    public CartService(ShopperSession shopper, StorefrontAnalytics analytics)
    {
        _shopper = shopper;
        _analytics = analytics;
    }

    public List<CartLine> Lines { get; } = new();
    public event Action? Changed;

    public int Count => Lines.Sum(l => l.Quantity);
    public decimal Total => Lines.Sum(l => l.LineTotal);
    public bool IsEmpty => Lines.Count == 0;

    public void Add(CartLine line)
    {
        var existing = Lines.FirstOrDefault(l => l.ProductVariantId == line.ProductVariantId);
        if (existing is null)
        {
            line.Quantity = Math.Clamp(line.Quantity, 1, Math.Max(1, line.AvailableStock));
            Lines.Add(line);
        }
        else
        {
            existing.Quantity = Math.Min(existing.Quantity + line.Quantity, Math.Max(1, line.AvailableStock));
        }
        Notify();
    }

    public void SetQuantity(int variantId, int quantity)
    {
        var line = Lines.FirstOrDefault(l => l.ProductVariantId == variantId);
        if (line is null) return;
        if (quantity <= 0) Lines.Remove(line);
        else line.Quantity = Math.Min(quantity, Math.Max(1, line.AvailableStock));
        Notify();
    }

    public void Remove(int variantId)
    {
        Lines.RemoveAll(l => l.ProductVariantId == variantId);
        Notify();
    }

    public void Clear()
    {
        Lines.Clear();
        Notify();
    }

    private void Notify()
    {
        Changed?.Invoke();
        _ = _analytics.SaveCartAsync(_shopper, Lines);
    }
}
