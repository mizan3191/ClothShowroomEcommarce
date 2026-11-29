using ClothShowroom.Domain.Entities;

namespace ClothShowroom.Web.Services;

public class CartService
{
    public List<CartLine> Lines { get; } = new();
    public void Add(CartLine line)
    {
        var existing = Lines.FirstOrDefault(l => l.ProductVariantId == line.ProductVariantId);
        if (existing is null) Lines.Add(line);
        else existing.Quantity += line.Quantity;
    }
    public void Remove(int variantId) => Lines.RemoveAll(l => l.ProductVariantId == variantId);
    public void Clear() => Lines.Clear();
    public decimal Total => Lines.Sum(l => l.LineTotal);
}
