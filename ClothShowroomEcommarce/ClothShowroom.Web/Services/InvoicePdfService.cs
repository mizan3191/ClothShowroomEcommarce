using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.Web.Services;

public class InvoicePdfService
{
    private readonly IOrderManager _orders;
    public InvoicePdfService(IOrderManager orders) => _orders = orders;

    public async Task<byte[]> GenerateAsync(int orderId)
    {
        var order = await _orders.GetAsync(orderId) ?? throw new Exception("Order not found");
        QuestPDF.Settings.License = LicenseType.Community;
        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Margin(40);
                page.Header().Text("ClothShowroom").FontSize(24).Bold().AlignCenter();
                page.Header().Text("123 Showroom Road, Dhaka, Bangladesh").FontSize(10).AlignCenter();
                page.Content().Column(col =>
                {
                    col.Spacing(8);
                    col.Item().Text($"Invoice #{order.Id}");
                    col.Item().Text($"Date: {order.CreatedAt:dd MMM yyyy}");
                    col.Item().Text($"Customer: {order.Customer?.FullName}");
                    col.Item().Text($"Phone: {order.Customer?.Phone}");
                    col.Item().Text($"Address: {order.Customer?.Address}");
                    col.Item().Text($"Status: {order.Status}");
                    col.Item().Table(t =>
                    {
                        t.ColumnsDefinition(c => { c.RelativeColumn(3); c.RelativeColumn(2); c.RelativeColumn(1); c.RelativeColumn(1); c.RelativeColumn(1); });
                        t.Header(h =>
                        {
                            h.Cell().Text("Item").Bold();
                            h.Cell().Text("SKU").Bold();
                            h.Cell().Text("Price").Bold();
                            h.Cell().Text("Qty").Bold();
                            h.Cell().Text("Line").Bold();
                        });
                        foreach (var i in order.Items)
                        {
                            t.Cell().Text(i.ProductName);
                            t.Cell().Text(i.Sku);
                            t.Cell().Text($"৳{i.UnitPrice:N0}");
                            t.Cell().Text(i.Quantity.ToString());
                            t.Cell().Text($"৳{i.LineTotal:N0}");
                        }
                    });
                    col.Item().AlignRight().Text($"Total: ৳{order.TotalAmount:N0}").Bold();
                    col.Item().AlignRight().Text($"Paid: ৳{order.Payments.Sum(p=>p.Amount):N0}");
                    col.Item().AlignRight().Text($"Due: ৳{order.TotalAmount - order.Payments.Sum(p=>p.Amount):N0}");
                    col.Item().PaddingTop(20).Text("Thank you for shopping with ClothShowroom.").Italic().AlignCenter();
                });
            });
        });
        return doc.GeneratePdf();
    }
}
