using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;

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
                page.Size(PageSizes.A4);
                page.Margin(40);
                page.DefaultTextStyle(x => x.FontSize(10).FontColor(Colors.Grey.Darken3));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("CLOTHIQUE").FontSize(20).Bold().FontColor(Colors.Green.Darken4);
                            c.Item().Text("Cloth Showroom").FontSize(9).FontColor(Colors.Grey.Medium);
                            c.Item().Text("123 Showroom Road, Dhaka, Bangladesh").FontSize(9);
                            c.Item().Text("+880 1700 000000 · hello@clothique.local").FontSize(9);
                        });
                        row.ConstantItem(150).Column(c =>
                        {
                            c.Item().AlignRight().Text("INVOICE").FontSize(18).Bold();
                            c.Item().AlignRight().Text(order.OrderNumber).FontSize(10);
                            c.Item().AlignRight().Text(order.CreatedAt.ToLocalTime().ToString("dd MMM yyyy")).FontSize(9);
                        });
                    });
                    col.Item().PaddingTop(14).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().PaddingTop(16).Column(col =>
                {
                    col.Spacing(8);

                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text("Billed to").FontSize(8).SemiBold().FontColor(Colors.Grey.Medium);
                            c.Item().Text(order.ContactName).SemiBold();
                            c.Item().Text(order.ContactPhone);
                            c.Item().Text(order.DeliveryAddress);
                            c.Item().Text(order.City);
                        });
                        row.ConstantItem(150).Column(c =>
                        {
                            c.Item().Text($"Status: {order.Status}").FontSize(9);
                            c.Item().Text($"Channel: {order.Channel}").FontSize(9);
                        });
                    });

                    col.Item().PaddingTop(10).Table(t =>
                    {
                        t.ColumnsDefinition(c =>
                        {
                            c.RelativeColumn(4);
                            c.RelativeColumn(2);
                            c.RelativeColumn(1.4f);
                            c.RelativeColumn(1);
                            c.RelativeColumn(1.6f);
                        });

                        t.Header(h =>
                        {
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(6).Text("Item").SemiBold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(6).Text("Options").SemiBold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(6).Text("Price").SemiBold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(6).Text("Qty").SemiBold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(6).AlignRight().Text("Line").SemiBold();
                        });

                        foreach (var i in order.Items)
                        {
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(6).Text(i.ProductName);
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(6).Text(i.Options);
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(6).Text($"Tk {i.UnitPrice:N0}");
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(6).Text(i.Quantity.ToString());
                            t.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(6).AlignRight().Text($"Tk {i.LineTotal:N0}");
                        }
                    });

                    col.Item().PaddingTop(10).AlignRight().Column(c =>
                    {
                        c.Item().Text($"Subtotal: Tk {order.Subtotal:N0}");
                        c.Item().Text($"Delivery: Tk {order.DeliveryCharge:N0}");
                        c.Item().Text($"Discount: - Tk {order.Discount:N0}");
                        c.Item().PaddingTop(3).Text($"Total: Tk {order.TotalAmount:N0}").Bold().FontSize(12);
                        c.Item().Text($"Payment: {PaymentLabels.Customer(order.RequestedPaymentMethod)}");
                        c.Item().Text($"Paid: Tk {order.PaidAmount:N0}");
                        c.Item().Text($"Due: Tk {order.DueAmount:N0}");
                        if (order.AwaitingOnlinePayment)
                            c.Item().Text($"TrxID {order.PaymentReference} — awaiting verification").FontSize(9);
                    });

                    col.Item().PaddingTop(20).AlignCenter().Text("Thank you for shopping with Clothique.")
                        .Italic().FontColor(Colors.Grey.Medium).FontSize(9);
                });
            });
        });

        return doc.GeneratePdf();
    }
}
