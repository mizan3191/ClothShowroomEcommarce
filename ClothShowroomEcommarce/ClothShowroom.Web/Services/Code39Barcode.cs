using System.Text;

namespace ClothShowroom.Web.Services;

/// <summary>
/// Minimal Code 39 encoder for the 80 mm thermal invoice so every printed sale
/// carries a real, scannable barcode. Code 39 is self-checking and needs no
/// checksum, which keeps the encoder tiny and the printed bars crisp.
/// </summary>
public static class Code39Barcode
{
    private const float Narrow = 1f;
    private const float Wide = 2.6f;
    private const float QuietZone = 10f;
    private const float InterCharacterGap = 1f;

    /// <summary>One vertical bar, positioned in module units from the left edge.</summary>
    public readonly record struct Bar(float X, float Width);

    // 9 elements per character — bar, space, bar, space, bar, space, bar, space, bar.
    // 'n' = narrow module, 'w' = wide module (every pattern carries exactly 3 wides).
    private static readonly Dictionary<char, string> s_Patterns = new()
    {
        ['0'] = "nnnwwnwnn", ['1'] = "wnnwnnnnw", ['2'] = "nnwwnnnnw", ['3'] = "wnwwnnnnn", ['4'] = "nnnwwnnnw",
        ['5'] = "wnnwwnnnn", ['6'] = "nnwwwnnnn", ['7'] = "nnnwnnwnw", ['8'] = "wnnwnnwnn", ['9'] = "nnwwnnwnn",
        ['A'] = "wnnnnwnnw", ['B'] = "nnwnnwnnw", ['C'] = "wnwnnwnnn", ['D'] = "nnnnwwnnw", ['E'] = "wnnnwwnnn",
        ['F'] = "nnwnwwnnn", ['G'] = "nnnnnwwnw", ['H'] = "wnnnnwwnn", ['I'] = "nnwnnwwnn", ['J'] = "nnnnwwwnn",
        ['K'] = "wnnnnnnww", ['L'] = "nnwnnnnww", ['M'] = "wnwnnnnwn", ['N'] = "nnnnwnnww", ['O'] = "wnnnwnnwn",
        ['P'] = "nnwnwnnwn", ['Q'] = "nnnnnnwww", ['R'] = "wnnnnnwwn", ['S'] = "nnwnnnwwn", ['T'] = "nnnnwnwwn",
        ['U'] = "wwnnnnnnw", ['V'] = "nwwnnnnnw", ['W'] = "wwwnnnnnn", ['X'] = "nwnnwnnnw", ['Y'] = "wwnnwnnnn",
        ['Z'] = "nwwnwnnnn",
        ['-'] = "nwnnnnwnw", ['.'] = "wwnnnnwnn", [' '] = "nwwnnnwnn", ['$'] = "nwnwnwnnn",
        ['/'] = "nwnwnnnwn", ['+'] = "nwnnnwnwn", ['%'] = "nnnwnwnwn", ['*'] = "nwnnwnwnn"
    };

    /// <summary>
    /// Encodes <paramref name="text"/> as Code 39 bars framed by the * start/stop
    /// character. Characters outside the Code 39 set are dropped so a stray symbol
    /// in an order number can never break the barcode.
    /// </summary>
    public static IReadOnlyList<Bar> Build(string? text, out float totalWidth)
    {
        var bars = new List<Bar>();
        var payload = new StringBuilder("*");
        foreach (var c in (text ?? string.Empty).ToUpperInvariant())
        {
            if (s_Patterns.ContainsKey(c))
                payload.Append(c);
        }
        payload.Append('*');

        var x = QuietZone;
        foreach (var c in payload.ToString())
        {
            var pattern = s_Patterns[c];
            for (var i = 0; i < pattern.Length; i++)
            {
                var width = pattern[i] == 'w' ? Wide : Narrow;
                if (i % 2 == 0) // even elements are bars, odd elements are spaces
                    bars.Add(new Bar(x, width));
                x += width;
            }
            x += InterCharacterGap;
        }

        // Drop the gap after the stop character and close with the trailing quiet zone.
        totalWidth = x - InterCharacterGap + QuietZone;
        return bars;
    }
}
