using System.Globalization;
using System.Text;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;

namespace ClothShowroom.Web.Services;

public class InvoicePdfService
{
    private const string Ink = "#1C1A16";
    private const string InkSoft = "#38342C";
    private const string Muted = "#756F63";
    private const string Line = "#E4DCCD";
    private const string Green = "#1E3A32";
    private const string Gold = "#B08442";

    private readonly IOrderManager _orders;
    private readonly IShowroomProfileManager _showroom;

    public InvoicePdfService(IOrderManager orders, IShowroomProfileManager showroom)
    {
        _orders = orders;
        _showroom = showroom;
    }

    public async Task<byte[]> GenerateAsync(int orderId)
    {
        var order = await _orders.GetAsync(orderId) ?? throw new Exception("Order not found");
        var showroom = await _showroom.GetAsync();
        var showroomAddress = string.Join(", ", (showroom.Address ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.Trim().TrimEnd(',').Trim())
            .Where(x => x.Length > 0));
        var showroomContact = string.Join(" · ", new[] { showroom.Phone, showroom.Email }
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        var brandMark = Pick(showroom.BrandMark, ShowroomProfile.DefaultBrandMark);
        var brandName = Pick(showroom.BrandName, ShowroomProfile.DefaultBrandName);
        var brandTagline = Pick(showroom.BrandTagline, ShowroomProfile.DefaultBrandTagline);
        var invoiceThanks = Pick(showroom.InvoiceThanks, ShowroomProfile.DefaultInvoiceThanks);
        var invoiceReturnNote = Pick(showroom.InvoiceReturnNote, ShowroomProfile.DefaultInvoiceReturnNote);
        QuestPDF.Settings.License = LicenseType.Community;

        var metaRows = BuildMetaRows(order);
        var deliveryLine = JoinAddress(order);
        // Diagonal 45° watermark — PAID / DUE / UNPAID / CANCELLED.
        var watermarkLabel = order.Status == OrderStatus.Cancelled
            ? "CANCELLED"
            : order.PaymentState switch
            {
                PaymentStatus.Paid => "PAID",
                PaymentStatus.Partial => "DUE",
                _ => order.DueAmount > 0 ? "DUE" : "UNPAID"
            };
        var barcodeBars = Code39Barcode.Build(order.OrderNumber, out var barcodeWidth);
        var barcodeSvg = BuildBarcodeSvg(barcodeBars, barcodeWidth);
        var printedAt = DateTime.Now.ToString("dd MMM yyyy · h:mm tt");

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.ContinuousSize(80, Unit.Millimetre);
                page.Margin(0);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(8).FontColor(Ink).LineHeight(1.35f));

                page.Content().Column(paper =>
                {
                    paper.Item().Height(1.2f, Unit.Millimetre).Background(Green);

                    paper.Item()
                        .PaddingHorizontal(4, Unit.Millimetre)
                        .PaddingTop(4, Unit.Millimetre)
                        .PaddingBottom(5, Unit.Millimetre)
                        .Column(col =>
                        {
                            // ── Brand ───────────────────────────────────────────
                            col.Item().AlignCenter().Width(24).Height(24).Background(Green)
                                .CornerRadius(6).AlignCenter().AlignMiddle()
                                .Text(brandMark).FontColor(Colors.White).Bold().FontSize(13);
                            col.Item().PaddingTop(4).AlignCenter().Text(brandName.ToUpperInvariant())
                                .Bold().FontSize(15).FontColor(Ink).LetterSpacing(0.18f);
                            col.Item().PaddingTop(1).AlignCenter().Text(brandTagline.ToUpperInvariant())
                                .Bold().FontSize(5.8f).FontColor(Gold).LetterSpacing(0.22f);
                            if (!string.IsNullOrWhiteSpace(showroomAddress))
                                col.Item().PaddingTop(1).AlignCenter().Text(showroomAddress).FontSize(6.5f).FontColor(Muted);
                            if (!string.IsNullOrWhiteSpace(showroomContact))
                                col.Item().AlignCenter().Text(showroomContact).FontSize(6.5f).FontColor(Muted);

                            col.Item().PaddingTop(7).LineHorizontal(0.6f).LineColor(Line);

                            // ── Invoice number + date ───────────────────────────
                            col.Item().PaddingTop(8).AlignCenter().Text(order.OrderNumber)
                                .Bold().FontSize(14).FontColor(Ink);
                            col.Item().PaddingTop(1).AlignCenter()
                                .Text(order.CreatedAt.ToLocalTime().ToString("dd MMM yyyy · h:mm tt"))
                                .FontSize(6.5f).FontColor(Muted);

                            // ── Meta ────────────────────────────────────────────
                            col.Item().PaddingTop(7).Background("#FAF8F2").Border(0.6f).BorderColor("#EFE9DC")
                                .Padding(7).Column(meta =>
                                {
                                    for (var i = 0; i < metaRows.Count; i++)
                                    {
                                        var isLast = i == metaRows.Count - 1;
                                        meta.Item().PaddingBottom(isLast ? 0 : 2).Row(row =>
                                        {
                                            row.RelativeItem().Text(metaRows[i].Label).FontSize(7).FontColor(Muted);
                                            row.RelativeItem(1.35f).AlignRight().Text(metaRows[i].Value)
                                                .FontSize(7).Bold().FontColor(Ink);
                                        });
                                    }
                                });

                            // ── Items ───────────────────────────────────────────
                            col.Item().PaddingTop(7).Row(row =>
                            {
                                row.RelativeItem().Text("ITEM").FontSize(5.8f).Bold().FontColor(Ink).LetterSpacing(0.16f);
                                row.ConstantItem(58).AlignRight().Text("AMOUNT").FontSize(5.8f).Bold().FontColor(Ink).LetterSpacing(0.16f);
                            });
                            col.Item().PaddingTop(2).LineHorizontal(1).LineColor(Ink);

                            foreach (var item in order.Items)
                            {
                                col.Item().PaddingTop(5).Row(row =>
                                {
                                    row.RelativeItem().Text(string.IsNullOrWhiteSpace(item.ProductName) ? "Item" : item.ProductName)
                                        .FontSize(8).Bold().FontColor(Ink);
                                    row.ConstantItem(58).AlignRight().Text(Money(item.LineTotal))
                                        .FontSize(8).Bold().FontColor(Ink);
                                });

                                var subParts = new List<string> { $"{item.Quantity} × {Money(item.UnitPrice)}" };
                                if (!string.IsNullOrWhiteSpace(item.Options)) subParts.Add(item.Options);
                                if (!string.IsNullOrWhiteSpace(item.Sku)) subParts.Add(item.Sku);
                                col.Item().PaddingTop(1).Text(string.Join(" · ", subParts)).FontSize(6.5f).FontColor(Muted);
                            }

                            // ── Totals ──────────────────────────────────────────
                            col.Item().PaddingTop(6).Row(row =>
                            {
                                row.RelativeItem().Text("Subtotal").FontSize(7).FontColor(Muted);
                                row.RelativeItem().AlignRight().Text(Money(order.Subtotal)).FontSize(7).Bold().FontColor(Ink);
                            });
                            col.Item().PaddingTop(2).Row(row =>
                            {
                                row.RelativeItem().Text("Delivery").FontSize(7).FontColor(Muted);
                                row.RelativeItem().AlignRight().Text(Money(order.DeliveryCharge)).FontSize(7).Bold().FontColor(Ink);
                            });
                            if (order.Discount > 0)
                            {
                                col.Item().PaddingTop(2).Row(row =>
                                {
                                    row.RelativeItem().Text("Discount").FontSize(7).FontColor(Muted);
                                    row.RelativeItem().AlignRight().Text($"−{Money(order.Discount)}").FontSize(7).Bold().FontColor("#047857");
                                });
                            }

                            // Plain bold total — no pill or filled bar. The 45° watermark
                            // layer is anchored to this row so short and long receipts place
                            // it in the same visual spot (just above TOTAL).
                            col.Item().PaddingTop(7).Layers(layers =>
                            {
                                // Declared before the primary layer → drawn underneath it, so the
                                // receipt text always stays crisp on top of the watermark.
                                // 72 mm = content width (80 mm page − 2 × 4 mm padding), so
                                // AlignCenter matches the paper centre; OffsetY lifts the 42 pt
                                // line so its centre sits 11 mm above the TOTAL row centre —
                                // the same anchor as the HTML receipt.
                                layers.Layer()
                                    .Unconstrained()
                                    .OffsetY(-19.2f, Unit.Millimetre)
                                    .Width(72, Unit.Millimetre)
                                    .AlignCenter()
                                    .Rotate(-45)
                                    .Text(watermarkLabel)
                                    .Bold().FontSize(42).FontColor("#D2D2D2").LetterSpacing(0.08f);

                                layers.PrimaryLayer().Row(row =>
                                {
                                    row.RelativeItem().Text("TOTAL").FontSize(7.5f).Bold().FontColor(Ink).LetterSpacing(0.16f);
                                    row.RelativeItem().AlignRight().Text(Money(order.TotalAmount)).FontSize(12).Bold().FontColor(Ink);
                                });
                            });

                            col.Item().PaddingTop(4).Row(row =>
                            {
                                row.RelativeItem().Text("Paid").FontSize(7).FontColor(Muted);
                                row.RelativeItem().AlignRight().Text(Money(order.PaidAmount)).FontSize(7).Bold().FontColor(Ink);
                            });
                            if (order.DueAmount > 0)
                            {
                                col.Item().PaddingTop(2).Row(row =>
                                {
                                    row.RelativeItem().Text("Due").FontSize(7).FontColor(Muted);
                                    row.RelativeItem().AlignRight().Text(Money(order.DueAmount)).FontSize(7).Bold().FontColor("#BE123C");
                                });
                            }
                            if (order.PaidAmount > order.TotalAmount)
                            {
                                col.Item().PaddingTop(2).Row(row =>
                                {
                                    row.RelativeItem().Text("Change").FontSize(7).FontColor(Muted);
                                    row.RelativeItem().AlignRight().Text(Money(order.PaidAmount - order.TotalAmount)).FontSize(7).Bold().FontColor(Ink);
                                });
                            }

                            // ── Payments ────────────────────────────────────────
                            if (order.Payments.Count > 0)
                            {
                                col.Item().PaddingTop(7).LineHorizontal(0.6f).LineColor("#D3C8B4");
                                foreach (var payment in order.Payments.OrderBy(p => p.PaidAt))
                                {
                                    var paymentMeta = payment.PaidAt.ToLocalTime().ToString("dd MMM, h:mm tt")
                                        + (string.IsNullOrWhiteSpace(payment.Reference) ? string.Empty : $" · #{ShortReference(payment.Reference)}");
                                    col.Item().PaddingTop(3).Row(row =>
                                    {
                                        row.ConstantItem(34).Text(PaymentLabels.Staff(payment.Method)).FontSize(6.5f).Bold().FontColor(InkSoft);
                                        row.RelativeItem().PaddingLeft(4).Text(paymentMeta).FontSize(6.3f).FontColor(Muted);
                                        row.ConstantItem(42).AlignRight().Text(Money(payment.Amount)).FontSize(6.5f).Bold().FontColor(Ink);
                                    });
                                }
                            }

                            // ── Fulfilment details ──────────────────────────────
                            if (!string.IsNullOrWhiteSpace(deliveryLine))
                            {
                                col.Item().PaddingTop(7).Border(0.6f).BorderColor(Line).Padding(7).Column(box =>
                                {
                                    box.Item().Text("DELIVER TO").FontSize(5.8f).Bold().FontColor(Muted).LetterSpacing(0.16f);
                                    if (!string.IsNullOrWhiteSpace(order.ContactName))
                                        box.Item().PaddingTop(2).Text(order.ContactName).FontSize(7).Bold().FontColor(Ink);
                                    if (!string.IsNullOrWhiteSpace(order.ContactPhone))
                                        box.Item().Text(order.ContactPhone).FontSize(7).FontColor(InkSoft);
                                    box.Item().Text(deliveryLine).FontSize(7).FontColor(InkSoft);
                                });
                            }
                            if (!string.IsNullOrWhiteSpace(order.Note))
                            {
                                col.Item().PaddingTop(7).Border(0.6f).BorderColor(Line).Padding(7).Column(box =>
                                {
                                    box.Item().Text("NOTE").FontSize(5.8f).Bold().FontColor(Muted).LetterSpacing(0.16f);
                                    box.Item().PaddingTop(2).Text(order.Note).FontSize(7).FontColor(InkSoft);
                                });
                            }

                            // ── Barcode ─────────────────────────────────────────
                            col.Item().PaddingTop(8).Height(28).Svg(barcodeSvg);
                            col.Item().PaddingTop(1).AlignCenter().Text(order.OrderNumber)
                                .FontSize(6).Bold().FontColor(InkSoft).LetterSpacing(0.18f);

                            // ── Footer ──────────────────────────────────────────
                            col.Item().PaddingTop(8).LineHorizontal(0.6f).LineColor("#D3C8B4");
                            col.Item().PaddingTop(6).AlignCenter().Text(invoiceThanks)
                                .FontSize(9).Bold().FontColor(Ink);
                            col.Item().PaddingTop(1).AlignCenter().Text(invoiceReturnNote)
                                .FontSize(6.5f).FontColor(Muted);
                            col.Item().PaddingTop(5).AlignCenter().Text($"{brandName} SALES · {printedAt}".ToUpperInvariant())
                                .FontSize(5.5f).Bold().FontColor("#9A9385").LetterSpacing(0.12f);
                        });
                });
            });
        });

        return doc.GeneratePdf();
    }

    private static List<(string Label, string Value)> BuildMetaRows(Order order)
    {
        var rows = new List<(string Label, string Value)>();
        if (!string.IsNullOrWhiteSpace(order.ContactName)) rows.Add(("Customer", order.ContactName));
        if (!string.IsNullOrWhiteSpace(order.ContactPhone)) rows.Add(("Phone", order.ContactPhone));
        rows.Add(("Order status", order.Status.ToString()));
        rows.Add(("Payment method", PaymentLabels.Customer(order.RequestedPaymentMethod)));
        if (order.AwaitingOnlinePayment) rows.Add(("Payment", "Awaiting verification"));
        if (PaymentLabels.IsOnline(order.RequestedPaymentMethod) && !string.IsNullOrWhiteSpace(order.PaymentSender))
            rows.Add(("Sender", order.PaymentSender));
        if (PaymentLabels.IsOnline(order.RequestedPaymentMethod) && !string.IsNullOrWhiteSpace(order.PaymentReference))
            rows.Add(("TrxID", order.PaymentReference));
        if (!string.IsNullOrWhiteSpace(order.HandledBy)) rows.Add(("Served by", order.HandledBy));
        return rows;
    }

    private static string JoinAddress(Order order) =>
        string.Join(", ", new[] { order.DeliveryAddress, order.City, order.Area }
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase));

    private static string BuildBarcodeSvg(IReadOnlyList<Code39Barcode.Bar> bars, float totalWidth)
    {
        var width = totalWidth.ToString("0.##", CultureInfo.InvariantCulture);
        var svg = new StringBuilder();
        svg.Append($"<svg xmlns='http://www.w3.org/2000/svg' width='{width}' height='40' viewBox='0 0 {width} 40' preserveAspectRatio='none'>");
        foreach (var bar in bars)
        {
            svg.Append($"<rect x='{bar.X.ToString("0.##", CultureInfo.InvariantCulture)}' y='0' width='{bar.Width.ToString("0.##", CultureInfo.InvariantCulture)}' height='40' fill='#000000'/>");
        }
        svg.Append("</svg>");
        return svg.ToString();
    }

    private static string ShortReference(string? reference)
    {
        var value = (reference ?? string.Empty).Trim();
        return value.Length <= 14 ? value : value[^14..];
    }

    private static string Pick(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static string Money(decimal amount) => $"Tk {amount:N0}";
}
