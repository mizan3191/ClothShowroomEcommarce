using System.Text;
using System.Text.RegularExpressions;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Search;

/// <summary>
/// In-memory typo tolerant matching for the storefront catalogue.
/// Exact / prefix / substring matches rank first, then token matches and finally
/// Damerau-Levenshtein fuzzy matches so "panzabi", "pangabi" or "pnjbi" still
/// find the Panjabi. All scoring runs over a cached snapshot, so a keystroke
/// never hits SQL Server.
/// </summary>
public static class ProductSearchEngine
{
    private static readonly Regex NonAlphaNumeric = new(@"[^\p{L}\p{Nd}]+", RegexOptions.Compiled);

    /// <summary>Common Banglish / Bangla spellings mapped to one canonical token.</summary>
    private static readonly Dictionary<string, string> Synonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["punjabi"] = "panjabi",
        ["panjabee"] = "panjabi",
        ["panjab"] = "panjabi",
        ["panjabi"] = "panjabi",
        ["পাঞ্জাবি"] = "panjabi",
        ["পাঞ্জাবী"] = "panjabi",
        ["sharee"] = "saree",
        ["shari"] = "saree",
        ["sari"] = "saree",
        ["শাড়ি"] = "saree",
        ["শাড়ী"] = "saree",
        ["shart"] = "shirt",
        ["শার্ট"] = "shirt",
        ["tshirt"] = "t-shirt",
        ["tee"] = "t-shirt",
        ["প্যান্ট"] = "pant",
        ["pants"] = "pant",
        ["jeans"] = "denim",
        ["jens"] = "denim",
        ["জিন্স"] = "denim",
        ["কুর্তি"] = "kurti",
        ["জ্যাকেট"] = "jacket",
        ["jaket"] = "jacket",
        ["jakit"] = "jacket",
        ["skarf"] = "scarf",
        ["স্কার্ফ"] = "scarf",
        ["ব্যাগ"] = "bag",
        ["বেল্ট"] = "belt",
        ["ড্রেস"] = "dress"
    };

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var folded = value.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        return NonAlphaNumeric.Replace(folded, " ").Trim();
    }

    private static string[] Tokenize(string? value) =>
        Normalize(value).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static string Canonical(string token) =>
        Synonyms.TryGetValue(token, out var canonical) ? canonical : token;

    /// <summary>Optimal string alignment distance (Levenshtein + transpositions), capped.</summary>
    public static int Distance(string source, string target, int max)
    {
        if (source == target) return 0;
        var n = source.Length;
        var m = target.Length;
        if (n == 0) return m;
        if (m == 0) return n;
        if (Math.Abs(n - m) > max) return max + 1;

        var prev2 = new int[m + 1];
        var prev = new int[m + 1];
        var current = new int[m + 1];
        for (var j = 0; j <= m; j++) prev[j] = j;

        for (var i = 1; i <= n; i++)
        {
            current[0] = i;
            var rowMin = current[0];
            for (var j = 1; j <= m; j++)
            {
                var cost = source[i - 1] == target[j - 1] ? 0 : 1;
                var value = Math.Min(Math.Min(current[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                if (i > 1 && j > 1 && source[i - 1] == target[j - 2] && source[i - 2] == target[j - 1])
                    value = Math.Min(value, prev2[j - 2] + 1);
                current[j] = value;
                if (value < rowMin) rowMin = value;
            }

            if (rowMin > max) return max + 1;

            var recycle = prev2;
            prev2 = prev;
            prev = current;
            current = recycle;
        }

        return prev[m];
    }

    public static double Similarity(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return 0;
        if (a == b) return 1;
        var longest = Math.Max(a.Length, b.Length);
        // Allow roughly one edit for every three characters, minimum one.
        var max = Math.Max(1, (int)Math.Ceiling(longest / 3.0));
        var distance = Distance(a, b, max);
        return distance > max ? 0 : 1.0 - (double)distance / longest;
    }

    public static List<SearchHit> Rank(IEnumerable<Product> products, string? query)
    {
        var queryTerm = Normalize(query);
        var hits = new List<SearchHit>();
        if (queryTerm.Length == 0) return hits;

        var queryTokens = Tokenize(queryTerm).Select(Canonical).Distinct().ToArray();

        foreach (var product in products)
        {
            var nameNorm = Normalize(product.Name);
            var keywordNorm = Normalize(product.SearchKeywords);
            var categoryNorm = Normalize(product.Category?.Name);
            var parentNorm = Normalize(product.Category?.ParentCategory?.Name);
            var brandNorm = Normalize(product.Brand);
            var fabricNorm = Normalize(product.Fabric);

            var nameTokens = Tokenize(nameNorm).Select(Canonical).ToArray();
            var keywordTokens = Tokenize(keywordNorm).Select(Canonical).ToArray();
            var facetTokens = Tokenize(string.Join(' ', brandNorm, fabricNorm, categoryNorm, parentNorm,
                string.Join(' ', product.Variants.Select(v => $"{v.Color} {v.Size}"))))
                .Select(Canonical).Distinct().ToArray();
            var descriptionTokens = Tokenize(product.Description).Select(Canonical).ToArray();

            var score = 0.0;
            var exact = false;
            var fuzzy = false;

            if (nameNorm == queryTerm) { score += 1400; exact = true; }
            else if (nameNorm.StartsWith(queryTerm, StringComparison.Ordinal)) { score += 1150; exact = true; }
            else if (nameNorm.Contains(queryTerm, StringComparison.Ordinal)) { score += 950; exact = true; }
            else if (keywordNorm.Contains(queryTerm, StringComparison.Ordinal)) { score += 870; exact = true; }
            else if (brandNorm.Contains(queryTerm, StringComparison.Ordinal) ||
                     fabricNorm.Contains(queryTerm, StringComparison.Ordinal) ||
                     categoryNorm.Contains(queryTerm, StringComparison.Ordinal) ||
                     parentNorm.Contains(queryTerm, StringComparison.Ordinal)) { score += 640; exact = true; }

            var allTokensMatched = true;
            foreach (var token in queryTokens)
            {
                var best = 0.0;
                var tokenFuzzy = false;

                foreach (var candidate in nameTokens)
                {
                    var value = MatchToken(token, candidate, exactWeight: 210, prefixWeight: 165, fuzzyCeiling: 130, out var isFuzzy);
                    if (value > best) { best = value; tokenFuzzy = isFuzzy; }
                }

                foreach (var candidate in keywordTokens)
                {
                    var value = MatchToken(token, candidate, exactWeight: 195, prefixWeight: 150, fuzzyCeiling: 110, out var isFuzzy);
                    if (value > best) { best = value; tokenFuzzy = isFuzzy; }
                }

                if (best < 100)
                {
                    foreach (var candidate in facetTokens)
                    {
                        if (candidate == token) { if (best < 110) { best = 110; tokenFuzzy = false; } }
                        else if (token.Length >= 2 && candidate.StartsWith(token, StringComparison.Ordinal))
                        {
                            if (best < 85) { best = 85; tokenFuzzy = false; }
                        }
                    }
                }

                if (best < 40)
                {
                    foreach (var candidate in descriptionTokens)
                    {
                        if (candidate == token && best < 50) { best = 50; tokenFuzzy = false; }
                    }
                }

                if (best <= 0)
                {
                    allTokensMatched = false;
                    break;
                }

                score += best;
                fuzzy |= tokenFuzzy;
            }

            if (!allTokensMatched || score <= 0) continue;

            if (product.IsFeatured) score += 4;

            hits.Add(new SearchHit
            {
                Product = product,
                Score = score,
                Exact = exact,
                Fuzzy = fuzzy
            });
        }

        return hits
            .OrderByDescending(h => h.Score)
            .ThenByDescending(h => h.Product.IsFeatured)
            .ThenBy(h => h.Product.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static double MatchToken(string token, string candidate, double exactWeight, double prefixWeight,
        double fuzzyCeiling, out bool isFuzzy)
    {
        isFuzzy = false;
        if (candidate == token) return exactWeight;
        if (token.Length >= 2 && candidate.StartsWith(token, StringComparison.Ordinal)) return prefixWeight;
        if (token.Length < 4) return 0;

        var similarity = Similarity(token, candidate);
        // 0.70 is enough for typical single/double letter slips (panzabi, pangabi, pnjbi).
        if (similarity < 0.70) return 0;

        isFuzzy = true;
        var value = 55 + (fuzzyCeiling - 55) * (similarity - 0.70) / 0.30;
        return Math.Min(fuzzyCeiling, Math.Max(55, value));
    }
}

public sealed class SearchHit
{
    public Product Product { get; init; } = null!;
    public double Score { get; init; }
    public bool Exact { get; init; }
    public bool Fuzzy { get; init; }
}
