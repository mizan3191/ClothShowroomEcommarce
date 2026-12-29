using System.Text;

namespace ClothShowroom.Web.Services;

/// <summary>
/// Scanner helpers shared by the barcode label printer and the counter sale till.
/// Labels carry a compact Code 39 code ("V" + variant id) because full SKUs can be
/// 40+ characters long and become too dense to scan on a 2.5–3 inch label. The till
/// still accepts a typed or scanned SKU as a fallback.
/// </summary>
public static class VariantBarcode
{
    /// <summary>The value encoded in the barcode printed on labels for a variant.</summary>
    public static string Compact(int variantId) => $"V{variantId}";

    /// <summary>Recognises a compact label code such as <c>V76</c>.</summary>
    public static bool TryParseCompact(string? raw, out int variantId)
    {
        variantId = 0;
        var text = (raw ?? string.Empty).Trim();
        return text.Length is > 1 and <= 10
               && (text[0] == 'V' || text[0] == 'v')
               && int.TryParse(text.AsSpan(1), out variantId)
               && variantId > 0;
    }

    /// <summary>
    /// Uppercases a SKU and drops characters Code 39 cannot encode. Applied to both
    /// the stored SKU and the scanned value so the two always compare equal.
    /// </summary>
    public static string NormalizeSku(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        foreach (var c in value.Trim().ToUpperInvariant())
        {
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c is '-' or '.' or ' ' or '$' or '/' or '+' or '%')
                sb.Append(c);
        }
        return sb.ToString().Trim();
    }
}
