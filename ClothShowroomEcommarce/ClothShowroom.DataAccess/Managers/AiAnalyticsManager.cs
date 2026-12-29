using System.Text.Json;
using System.Text.RegularExpressions;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.DataAccess.Search;
using ClothShowroom.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClothShowroom.DataAccess.Managers;

/// <summary>
/// Read-only analytics tools for the admin AI assistant. Every method returns
/// aggregates only — no customer names, phones, addresses, notes or secrets are
/// ever loaded, and nothing is written back. Query shapes follow
/// docs/AI-Database-Access-Policy.md.
/// </summary>
public class AiAnalyticsManager : IAiAnalyticsManager
{
    private readonly AppDbContext _db;
    private readonly ProductCatalogCache _catalog;

    public AiAnalyticsManager(AppDbContext db, ProductCatalogCache catalog)
    {
        _db = db;
        _catalog = catalog;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// Words that appear in everyday questions and must never be fuzzy-matched to a
    /// catalogue name (otherwise "holo" can be read as the "polo" keyword).
    /// </summary>
    private static readonly HashSet<string> GenericQuestionWords = new(StringComparer.Ordinal)
    {
        "order", "orders", "stock", "product", "products", "customer", "customers",
        "payment", "payments", "total", "report", "summary", "sale", "sales", "unit", "units",
        "bikri", "bikry", "bikroy", "kena", "kina", "kroy", "taka", "koto", "ajke", "aj",
        "today", "holo", "hoyeche", "hoyche", "hoye", "kore", "kora", "dao", "daw", "ki",
        "keno", "kivabe", "kibhabe", "kothay", "kothae", "kotoguli", "kotogulo"
    };

    private static DateTime Local(DateTime utc) => utc.AddHours(6);

    private static string ChannelLabel(OrderChannel channel) =>
        channel == OrderChannel.Counter ? "কাউন্টার" : "অনলাইন";

    private static string MethodLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "ক্যাশ",
        PaymentMethod.Bkash => "বিকাশ",
        PaymentMethod.Nagad => "নগদ",
        PaymentMethod.Card => "কার্ড",
        PaymentMethod.MobileBanking => "মোবাইল ব্যাংকিং",
        PaymentMethod.BankTransfer => "ব্যাংক ট্রান্সফার",
        _ => method.ToString()
    };

    private static string StatusLabel(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "পেন্ডিং (কনফার্মের অপেক্ষায়)",
        OrderStatus.Confirmed => "কনফার্মড (প্রস্তুত হচ্ছে)",
        OrderStatus.Packed => "প্যাকড (ডেলিভারির জন্য প্রস্তুত)",
        OrderStatus.ReadyForPickup => "পিকআপের অপেক্ষায়",
        OrderStatus.Shipped => "শিপড",
        OrderStatus.Delivered => "ডেলিভারড",
        OrderStatus.Cancelled => "বাতিল",
        _ => status.ToString()
    };

    // ── Catalog resolution (product / category / brand names) ───────────

    /// <summary>
    /// Finds the product/category/brand phrase a manager meant, tolerating typos.
    /// It reuses the storefront search engine, so the AI understands the same
    /// <c>SearchKeywords</c> synonyms ("punjabi", "পাঞ্জাবি", "saree", …) and
    /// spelling slips ("panzabi", "three peice") as the shop search.
    /// Returns the canonical DB-side phrase (never the customer's typo) so the
    /// filter below can match it with a plain, read-only <c>Contains</c>.
    /// </summary>
    public async Task<string?> FindCatalogMatchAsync(string question)
    {
        var q = ProductSearchEngine.Normalize(question);
        if (q.Length == 0) return null;

        var catalog = await _catalog.GetAsync();
        var candidates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        void Add(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            // SearchKeywords is comma separated; each piece is its own synonym phrase.
            foreach (var piece in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var norm = ProductSearchEngine.Normalize(piece);
                if (norm.Length >= 3) candidates.TryAdd(norm, piece.Trim());
            }
        }

        foreach (var p in catalog)
        {
            Add(p.Name);
            Add(p.Brand);
            Add(p.Fabric);
            Add(p.SearchKeywords);
            Add(p.Category?.Name);
            Add(p.Category?.ParentCategory?.Name);
        }

        // 1) Whole phrase already present in the question — longest wins.
        var padded = " " + q + " ";
        string? bestNorm = null;
        string? bestRaw = null;
        foreach (var (norm, raw) in candidates)
        {
            if (!padded.Contains(" " + norm + " ", StringComparison.Ordinal)) continue;
            if (bestNorm is null || norm.Length > bestNorm.Length)
            {
                bestNorm = norm;
                bestRaw = raw;
            }
        }
        if (bestRaw is not null) return bestRaw;

        // 2) Typo-tolerant token match across the whole candidate phrase.
        // Generic question words are excluded so "holo" cannot fuzzy-match "polo"
        // and turn a whole-showroom sales question into a Polo product question.
        var qTokens = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var bestScore = 0.0;
        bestNorm = null;
        bestRaw = null;

        foreach (var (norm, raw) in candidates)
        {
            if (GenericQuestionWords.Contains(norm)) continue;

            var cTokens = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (cTokens.Length == 0 || cTokens.Max(t => t.Length) < 4) continue;

            var total = 0.0;
            var allMatched = true;
            foreach (var ct in cTokens)
            {
                var best = 0.0;
                foreach (var qt in qTokens)
                {
                    if (qt == ct) { best = 1.0; break; }
                    // Short words need an exact hit; typo tolerance starts at 5 letters
                    // so small generic words do not drift onto product names.
                    if (ct.Length >= 5 && qt.Length >= 5)
                    {
                        var similarity = ProductSearchEngine.Similarity(qt, ct);
                        if (similarity >= 0.75) best = Math.Max(best, similarity);
                    }
                    else if (ct.Length >= 3 &&
                             (qt.StartsWith(ct, StringComparison.Ordinal) || ct.StartsWith(qt, StringComparison.Ordinal)))
                    {
                        best = Math.Max(best, 0.6);
                    }
                }

                if (best <= 0) { allMatched = false; break; }
                total += best * ct.Length;
            }

            if (!allMatched || total <= 0) continue;

            var score = total / cTokens.Sum(t => (double)t.Length);
            if (score < 0.75) continue;
            if (score > bestScore + 0.001 ||
                (Math.Abs(score - bestScore) <= 0.001 && bestNorm is not null && norm.Length > bestNorm.Length))
            {
                bestScore = score;
                bestNorm = norm;
                bestRaw = raw;
            }
        }

        return bestRaw;
    }

    private sealed record CatalogFilter(
        HashSet<int> ProductIds,
        HashSet<int> VariantIds,
        HashSet<string> ProductNames,
        bool Found);

    /// <summary>
    /// Resolves a spoken product/category/brand phrase to concrete product ids.
    /// Parent categories include their child categories (e.g. Women's Fashion → Three Piece).
    /// </summary>
    private async Task<CatalogFilter> ResolveFilterAsync(string search)
    {
        search = search.Trim();

        var categories = await _db.Categories.AsNoTracking()
            .Where(c => c.IsActive)
            .Select(c => new { c.Id, c.Name, c.ParentCategoryId })
            .ToListAsync();

        var matchedCategories = categories
            .Where(c => c.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .Select(c => c.Id)
            .ToHashSet();

        // Pull in descendants of any matched parent category.
        var grew = true;
        while (grew)
        {
            grew = false;
            foreach (var category in categories)
            {
                if (category.ParentCategoryId is int parent
                    && matchedCategories.Contains(parent)
                    && matchedCategories.Add(category.Id))
                {
                    grew = true;
                }
            }
        }

        var products = await _db.Products.AsNoTracking()
            .Where(p => p.IsActive)
            .Select(p => new { p.Id, p.Name, p.Brand, p.Fabric, p.SearchKeywords, p.CategoryId })
            .ToListAsync();

        var productIds = products
            .Where(p => p.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || p.Brand.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || p.Fabric.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || p.SearchKeywords.Contains(search, StringComparison.OrdinalIgnoreCase)
                        || (p.CategoryId is int categoryId && matchedCategories.Contains(categoryId)))
            .Select(p => p.Id)
            .ToHashSet();

        var productNames = products
            .Where(p => productIds.Contains(p.Id))
            .Select(p => p.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var variantIds = productIds.Count == 0
            ? new HashSet<int>()
            : (await _db.ProductVariants.AsNoTracking()
                .Where(v => v.IsActive && productIds.Contains(v.ProductId))
                .Select(v => v.Id)
                .ToListAsync()).ToHashSet();

        return new CatalogFilter(productIds, variantIds, productNames, productIds.Count > 0);
    }

    private static AiToolResult NotFoundResult(string search, string tool, string rangeLabel = "বর্তমান স্টক") => new()
    {
        Tool = tool,
        RangeLabel = rangeLabel,
        Headline = $"«{search}» নামে কোনো প্রোডাক্ট বা ক্যাটাগরি পাওয়া যায়নি। নামের কিছু অংশ দিয়ে আবার চেষ্টা করুন — যেমন «Three Piece» বা «Panjabi»।",
        Table = new AiTable
        {
            Title = "নাম মেলেনি",
            Columns = new() { "খোঁজা হয়েছে", "পরামর্শ" },
            Rows = new()
            {
                new() { search, "প্রোডাক্ট পেজে নাম দেখে নিন, তারপর নামের অংশ লিখুন।" }
            },
            Footer = "AI শুধু পড়তে পারে; নাম ভুল হলে কিছু বানিয়ে বলে না।"
        },
        RowCount = 0,
        DataJson = JsonSerializer.Serialize(new { filter = search, found = false }, JsonOptions)
    };

    private static string VariantLabel(string size, string color, string sku)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(size)) parts.Add(size.Trim());
        if (!string.IsNullOrWhiteSpace(color)) parts.Add(color.Trim());
        if (parts.Count == 0) parts.Add(string.IsNullOrWhiteSpace(sku) ? "—" : sku.Trim());
        return string.Join("/", parts);
    }

    // ── Colour / size understanding (Bangla + Banglish + English) ───────

    /// <summary>Spoken colour words (Bangla, Banglish, English) mapped to canonical English colour names.</summary>
    private static readonly Dictionary<string, string> ColorSynonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        // Bangla (suffix-tolerant matching is used for these)
        ["কালো"] = "Black", ["কাল"] = "Black",
        ["সাদা"] = "White",
        ["লাল"] = "Red",
        ["নীল"] = "Blue", ["নীলা"] = "Blue",
        ["আকাশি"] = "Sky", ["আকাশী"] = "Sky",
        ["সবুজ"] = "Green",
        ["হলুদ"] = "Yellow",
        ["গোলাপি"] = "Pink", ["গোলাপী"] = "Pink",
        ["কমলা"] = "Orange",
        ["বেগুনি"] = "Purple", ["বেগুনী"] = "Purple",
        ["বাদামি"] = "Brown", ["বাদামী"] = "Brown", ["চকলেট"] = "Brown",
        ["ধূসর"] = "Gray", ["ধুসর"] = "Gray",
        ["মেরুন"] = "Maroon",
        ["নেভি"] = "Navy",
        ["ক্রিম"] = "Cream",
        ["সোনালি"] = "Gold", ["গোল্ড"] = "Gold",
        ["টিল"] = "Teal", ["ফিরোজা"] = "Teal",
        ["চারকোল"] = "Charcoal",
        ["আইভরি"] = "Ivory",
        ["সেজ"] = "Sage",
        ["ন্যাচারাল"] = "Natural",
        ["বেইজ"] = "Beige", ["বিজ"] = "Beige",
        // Banglish
        ["kalo"] = "Black", ["kalu"] = "Black", ["kala"] = "Black", ["kaloo"] = "Black",
        ["shada"] = "White", ["sada"] = "White", ["sheda"] = "White",
        ["lal"] = "Red", ["laal"] = "Red",
        ["nil"] = "Blue", ["neel"] = "Blue", ["nill"] = "Blue",
        ["akashi"] = "Sky", ["aakashi"] = "Sky", ["akashy"] = "Sky",
        ["sobuj"] = "Green", ["shobuj"] = "Green", ["shobooj"] = "Green",
        ["holud"] = "Yellow", ["holod"] = "Yellow", ["hulud"] = "Yellow",
        ["golapi"] = "Pink", ["gulapi"] = "Pink", ["golapy"] = "Pink",
        ["komola"] = "Orange", ["komla"] = "Orange", ["kumla"] = "Orange",
        ["beguni"] = "Purple", ["beguny"] = "Purple",
        ["badami"] = "Brown", ["bodami"] = "Brown", ["badamy"] = "Brown", ["chocolate"] = "Brown",
        ["dhusor"] = "Gray", ["dhushor"] = "Gray", ["dusor"] = "Gray",
        ["merun"] = "Maroon", ["marun"] = "Maroon",
        ["nebi"] = "Navy", ["nabi"] = "Navy", ["nevy"] = "Navy",
        ["krim"] = "Cream",
        ["sonali"] = "Gold", ["shonali"] = "Gold",
        ["teel"] = "Teal",
        ["charcol"] = "Charcoal", ["charkol"] = "Charcoal",
        ["aivori"] = "Ivory",
        ["bej"] = "Beige", ["beij"] = "Beige",
        // English
        ["black"] = "Black", ["white"] = "White", ["red"] = "Red", ["blue"] = "Blue",
        ["sky"] = "Sky", ["green"] = "Green", ["yellow"] = "Yellow", ["pink"] = "Pink",
        ["orange"] = "Orange", ["purple"] = "Purple", ["brown"] = "Brown", ["grey"] = "Gray",
        ["gray"] = "Gray", ["maroon"] = "Maroon", ["navy"] = "Navy", ["cream"] = "Cream",
        ["gold"] = "Gold", ["teal"] = "Teal", ["charcoal"] = "Charcoal", ["ivory"] = "Ivory",
        ["sage"] = "Sage", ["natural"] = "Natural", ["beige"] = "Beige", ["indigo"] = "Indigo",
        ["olive"] = "Olive"
    };

    private static readonly Dictionary<string, string> ColorBangla = new(StringComparer.OrdinalIgnoreCase)
    {
        ["black"] = "কালো", ["white"] = "সাদা", ["red"] = "লাল", ["blue"] = "নীল", ["sky"] = "আকাশি",
        ["green"] = "সবুজ", ["yellow"] = "হলুদ", ["pink"] = "গোলাপি", ["orange"] = "কমলা",
        ["purple"] = "বেগুনি", ["brown"] = "বাদামি", ["gray"] = "ধূসর", ["maroon"] = "মেরুন",
        ["navy"] = "নেভি", ["cream"] = "ক্রিম", ["gold"] = "সোনালি", ["teal"] = "টিল",
        ["charcoal"] = "চারকোল", ["ivory"] = "আইভরি", ["sage"] = "সেজ", ["natural"] = "ন্যাচারাল",
        ["beige"] = "বেইজ", ["indigo"] = "ইন্ডিগো", ["olive"] = "অলিভ"
    };

    private static readonly Dictionary<string, string> SizeSynonyms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["medium"] = "M", ["midium"] = "M", ["মিডিয়াম"] = "M", ["মিডিয়াম"] = "M",
        ["large"] = "L", ["larj"] = "L", ["লার্জ"] = "L",
        ["small"] = "S", ["smol"] = "S", ["স্মল"] = "S",
        ["extra large"] = "XL", ["xlarge"] = "XL", ["exlarge"] = "XL",
        ["double xl"] = "XXL",
        ["free size"] = "Free", ["freesize"] = "Free", ["ফ্রি"] = "Free", ["ফ্রি সাইজ"] = "Free"
    };

    private static readonly string[] StandardSizes = { "xs", "s", "m", "l", "xl", "xxl", "xxxl", "2xl", "3xl", "4xl" };

    private sealed record VariantFacets(
        List<string> Colors,
        List<string> Sizes,
        string? MissingColor,
        string? MissingSize)
    {
        public static readonly VariantFacets None = new(new(), new(), null, null);
        public bool HasFilter => Colors.Count > 0 || Sizes.Count > 0;
        public bool Requested => HasFilter || MissingColor is not null || MissingSize is not null;

        public string ColorText => Colors.Count == 0 ? "" : string.Join(", ", Colors.Select(ColorLabel));
        public string SizeText => string.Join(", ", Sizes);

        /// <summary>e.g. "কালো (Black) রঙে " / "L সাইজে " / "কালো (Black) রঙে L সাইজে ".</summary>
        public string Phrase
        {
            get
            {
                var parts = new List<string>();
                if (Colors.Count > 0) parts.Add($"{ColorText} রঙে");
                if (Sizes.Count > 0) parts.Add($"{SizeText} সাইজে");
                return parts.Count == 0 ? "" : string.Join(" ", parts) + " ";
            }
        }
    }

    private static string ColorLabel(string dbColor)
    {
        var c = (dbColor ?? "").Trim();
        if (c.Length == 0) return "—";
        var parts = ProductSearchEngine.Normalize(c).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var bn = parts.Select(p => ColorBangla.TryGetValue(p, out var b) ? b : null).FirstOrDefault(b => b is not null);
        return bn is null ? c : $"{bn} ({c})";
    }

    private static string NormalizeDigits(string value)
    {
        var chars = value.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            if (chars[i] is >= '০' and <= '৯') chars[i] = (char)('0' + (chars[i] - '০'));
        return new string(chars);
    }

    private static bool IsBangla(string text) => text.Any(ch => ch is >= '\u0980' and <= '\u09FF');

    /// <summary>
    /// Splits a question into words without NFKC folding: Bangla vowel signs (matras) are
    /// combining marks, and the storefront normalizer strips those, which would break
    /// words like "কালো" into single letters. Punctuation is treated as a separator.
    /// </summary>
    private static List<string> QuestionTokens(string value)
    {
        var lowered = value.ToLowerInvariant();
        var sb = new System.Text.StringBuilder(lowered.Length);
        foreach (var ch in lowered)
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch);
            var keep = char.IsLetterOrDigit(ch)
                       || cat is System.Globalization.UnicodeCategory.NonSpacingMark
                           or System.Globalization.UnicodeCategory.SpacingCombiningMark
                           or System.Globalization.UnicodeCategory.EnclosingMark;
            sb.Append(keep ? ch : ' ');
        }
        return sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private static bool HasStandalone(string rawLower, string word) =>
        Regex.IsMatch(rawLower, $@"(?<![\p{{L}}\p{{N}}'’]){Regex.Escape(word)}(?![\p{{L}}\p{{N}}'’])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Maps one question token to a canonical colour name (Bangla, Banglish or English, typos tolerated).</summary>
    private static string? ResolveColorToken(string token)
    {
        if (token.Length == 0) return null;
        if (ColorSynonyms.TryGetValue(token, out var direct)) return direct;

        // Bangla words take suffixes (কালোয়, কালোর, সাদাটা) — allow a prefix match.
        if (IsBangla(token))
        {
            foreach (var (key, value) in ColorSynonyms)
            {
                if (key.Length < 3 || !IsBangla(key)) continue;
                if (token.Contains(key, StringComparison.OrdinalIgnoreCase)) return value;
            }
            return null;
        }

        // Typo tolerance for English / Banglish colour words (blak, nevy, …).
        if (token.Length >= 4 && token.All(char.IsLetter))
        {
            foreach (var (key, value) in ColorSynonyms)
            {
                if (key.Length < 4 || IsBangla(key)) continue;
                if (ProductSearchEngine.Similarity(token, key) >= 0.8) return value;
            }
        }
        return null;
    }

    private static bool MentionsSize(string rawLower, List<string> tokens, string size)
    {
        var s = size.Trim().ToLowerInvariant();
        if (s.Length == 0) return false;

        if (s == "free")
            return tokens.Contains("free") || rawLower.Contains("ফ্রি", StringComparison.Ordinal);

        foreach (var (key, mapped) in SizeSynonyms)
        {
            if (!mapped.Equals(s, StringComparison.OrdinalIgnoreCase)) continue;
            if (tokens.Contains(key, StringComparer.OrdinalIgnoreCase)) return true;
            if (rawLower.Contains(key, StringComparison.OrdinalIgnoreCase)) return true;
        }

        if (IsBangla(s)) return rawLower.Contains(s, StringComparison.Ordinal);

        // Latin sizes (M, L, XL, 32, 2-3Y, …): standalone word only, so "women's" is never size S.
        return HasStandalone(rawLower, s);
    }

    /// <summary>
    /// Reads the colour(s) and size(s) a manager asked about (e.g. «কালো রঙের», «L সাইজে»)
    /// and matches them against the variants in scope. Only the catalogue's own colour and
    /// size values are matched; nothing outside the variants is read.
    /// </summary>
    private static VariantFacets DetectVariantFacets(
        string? question, IEnumerable<(string? Color, string? Size)> variants, string? productPhrase)
    {
        if (string.IsNullOrWhiteSpace(question)) return VariantFacets.None;

        var raw = NormalizeDigits(question).ToLowerInvariant();
        var tokens = QuestionTokens(NormalizeDigits(question));

        // Drop the words that make up the product/category name itself so a colour or
        // size word inside the name cannot be mistaken for a filter.
        if (!string.IsNullOrWhiteSpace(productPhrase))
        {
            var phraseTokens = QuestionTokens(productPhrase);
            foreach (var pt in phraseTokens)
            {
                var idx = tokens.FindIndex(t => t.Equals(pt, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) tokens.RemoveAt(idx);
            }
        }

        var variantList = variants.ToList();
        var dbColors = variantList.Select(v => (v.Color ?? "").Trim()).Where(c => c.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var dbSizes = variantList.Select(v => (v.Size ?? "").Trim()).Where(s => s.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // 1) Colours.
        var askedColors = new List<string>();
        foreach (var token in tokens)
        {
            var canonical = ResolveColorToken(token);
            if (canonical is not null && !askedColors.Contains(canonical, StringComparer.OrdinalIgnoreCase))
                askedColors.Add(canonical);
        }

        var matchedColors = new List<string>();
        foreach (var dbColor in dbColors)
        {
            var parts = ProductSearchEngine.Normalize(dbColor).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            if (parts.Any(part => askedColors.Contains(part, StringComparer.OrdinalIgnoreCase)))
                matchedColors.Add(dbColor);
        }

        string? missingColor = null;
        if (matchedColors.Count == 0 && askedColors.Count > 0)
        {
            var c = askedColors[0];
            missingColor = ColorBangla.TryGetValue(c, out var bn) && !c.Equals(bn, StringComparison.OrdinalIgnoreCase)
                ? $"{bn} ({c})"
                : c;
        }

        // 2) Sizes.
        var matchedSizes = new List<string>();
        foreach (var size in dbSizes)
            if (MentionsSize(raw, tokens, size)) matchedSizes.Add(size);

        string? missingSize = null;
        if (matchedSizes.Count == 0)
        {
            foreach (var token in tokens)
            {
                if (!SizeSynonyms.TryGetValue(token, out var mapped)) continue;
                if (!dbSizes.Any(d => d.Equals(mapped, StringComparison.OrdinalIgnoreCase)))
                {
                    missingSize = mapped;
                    break;
                }
            }
            if (missingSize is null)
            {
                foreach (var std in StandardSizes)
                {
                    if (!HasStandalone(raw, std)) continue;
                    if (!dbSizes.Any(d => d.Equals(std, StringComparison.OrdinalIgnoreCase)))
                    {
                        missingSize = std.ToUpperInvariant();
                        break;
                    }
                }
            }
        }

        return new VariantFacets(matchedColors, matchedSizes, missingColor, missingSize);
    }

    private static bool OptionsMatchFacets(string? options, VariantFacets facets)
    {
        var parts = (options ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;
        var colorOk = facets.Colors.Count == 0
                      || parts.Any(p => facets.Colors.Any(c => p.Equals(c, StringComparison.OrdinalIgnoreCase)));
        var sizeOk = facets.Sizes.Count == 0
                     || parts.Any(p => facets.Sizes.Any(s => p.Equals(s, StringComparison.OrdinalIgnoreCase)));
        return colorOk && sizeOk;
    }

    // ── 1. Sales summary ────────────────────────────────────────────────
    public async Task<AiToolResult> GetSalesSummaryAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel)
    {
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= fromUtc && o.CreatedAt < toUtcExclusive)
            .Select(o => new
            {
                o.Id,
                o.Status,
                o.Channel,
                o.TotalAmount,
                o.CreatedAt
            })
            .ToListAsync();

        var valid = orders.Where(o => o.Status != OrderStatus.Cancelled).ToList();
        var cancelled = orders.Count - valid.Count;
        var revenue = valid.Sum(o => o.TotalAmount);
        var orderCount = valid.Count;
        var aov = orderCount > 0 ? revenue / orderCount : 0m;

        var units = await (from i in _db.OrderItems.AsNoTracking()
                           join o in _db.Orders.AsNoTracking() on i.OrderId equals o.Id
                           where o.CreatedAt >= fromUtc && o.CreatedAt < toUtcExclusive
                                 && o.Status != OrderStatus.Cancelled
                           select i.Quantity).SumAsync();

        // COGS of the units actually sold in this window (cancelled excluded).
        var soldByVariant = await (from i in _db.OrderItems.AsNoTracking()
                                   join o in _db.Orders.AsNoTracking() on i.OrderId equals o.Id
                                   where o.CreatedAt >= fromUtc && o.CreatedAt < toUtcExclusive
                                         && o.Status != OrderStatus.Cancelled
                                   group i by i.ProductVariantId into g
                                   select new { VariantId = g.Key, Qty = g.Sum(x => x.Quantity) })
            .ToListAsync();

        var costs = await GetAverageCostsAsync(soldByVariant.Select(s => s.VariantId));
        var cogs = 0m;
        var uncostedUnits = 0;
        foreach (var line in soldByVariant)
        {
            if (costs.TryGetValue(line.VariantId, out var avg) && avg > 0) cogs += avg * line.Qty;
            else uncostedUnits += line.Qty;
        }

        var collected = await _db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= fromUtc && p.PaidAt < toUtcExclusive)
            .SumAsync(p => (decimal?)p.Amount) ?? 0m;

        var orderIds = valid.Select(o => o.Id).ToList();
        var paidByOrder = orderIds.Count == 0
            ? new Dictionary<int, decimal>()
            : await _db.Payments.AsNoTracking()
                .Where(p => orderIds.Contains(p.OrderId))
                .GroupBy(p => p.OrderId)
                .Select(g => new { OrderId = g.Key, Paid = g.Sum(x => x.Amount) })
                .ToDictionaryAsync(x => x.OrderId, x => x.Paid);

        var due = valid.Sum(o => Math.Max(0m, o.TotalAmount - (paidByOrder.TryGetValue(o.Id, out var paid) ? paid : 0m)));

        var byChannel = valid
            .GroupBy(o => o.Channel)
            .Select(g => new
            {
                Channel = ChannelLabel(g.Key),
                Orders = g.Count(),
                Revenue = g.Sum(x => x.TotalAmount)
            })
            .OrderByDescending(x => x.Revenue)
            .ToList();

        var daily = valid
            .GroupBy(o => Local(o.CreatedAt).Date)
            .OrderBy(g => g.Key)
            .Select(g => new
            {
                Date = g.Key.ToString("yyyy-MM-dd"),
                Orders = g.Count(),
                Revenue = g.Sum(x => x.TotalAmount)
            })
            .ToList();

        var profit = revenue - cogs;
        var table = new AiTable
        {
            Title = "চ্যানেল অনুযায়ী বিক্রি",
            Columns = new() { "চ্যানেল", "অর্ডার", "বিক্রি" },
            Rows = byChannel
                .Select(c => new List<string> { c.Channel, AiText.Number(c.Orders), AiText.Money(c.Revenue) })
                .ToList(),
            Footer = orderCount == 0 ? "এই সময়ে কোনো অর্ডার নেই।" : $"মোট {AiText.Number(orderCount)}টি অর্ডার"
        };

        var headline = orderCount == 0
            ? $"{rangeLabel}: এই সময়ে কোনো অর্ডার পাওয়া যায়নি।"
            : $"{rangeLabel}: মোট বিক্রি {AiText.Money(revenue)}, অর্ডার {AiText.Number(orderCount)}টি (গড় অর্ডার {AiText.Money(aov)})। " +
              $"আদায় {AiText.Money(collected)}, বাকি {AiText.Money(due)}। " +
              $"বিক্রিত পণ্যের ক্রয় খরচ {AiText.Money(cogs)}, আনুমানিক মোট লাভ {AiText.Money(profit)}।" +
              (cancelled > 0 ? $" বাতিল অর্ডার {AiText.Number(cancelled)}টি।" : "") +
              (uncostedUnits > 0 ? $" {AiText.Number(uncostedUnits)}টি ইউনিটের ক্রয় খরচ পাওয়া যায়নি, তাই লাভের হিসাবে সেটি বাদ।" : "");

        return new AiToolResult
        {
            Tool = "GetSalesSummary",
            RangeLabel = rangeLabel,
            Headline = headline,
            Table = table,
            RowCount = orderCount,
            DataJson = JsonSerializer.Serialize(new
            {
                period = rangeLabel,
                revenue,
                orders = orderCount,
                units,
                collected,
                due,
                cancelledOrders = cancelled,
                cogs,
                grossProfit = profit,
                averageOrderValue = aov,
                byChannel,
                dailyTrend = daily
            }, JsonOptions)
        };
    }

    // ── 2. Top products ─────────────────────────────────────────────────
    public async Task<AiToolResult> GetTopProductsAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel, int take = 5, string? search = null)
    {
        take = Math.Clamp(take, 1, 20);

        CatalogFilter? filter = null;
        if (!string.IsNullOrWhiteSpace(search))
        {
            filter = await ResolveFilterAsync(search);
            if (!filter.Found) return NotFoundResult(search, "GetTopProducts");
        }

        var query = from i in _db.OrderItems.AsNoTracking()
                    join o in _db.Orders.AsNoTracking() on i.OrderId equals o.Id
                    where o.CreatedAt >= fromUtc && o.CreatedAt < toUtcExclusive
                          && o.Status != OrderStatus.Cancelled
                    select i;

        if (filter is not null)
        {
            var variantIds = filter.VariantIds;
            var names = filter.ProductNames;
            query = query.Where(i => variantIds.Contains(i.ProductVariantId) || names.Contains(i.ProductName));
        }

        var rows = await (from i in query
                          group i by new { i.ProductName, i.Sku, i.ProductVariantId } into g
                          orderby g.Sum(x => x.UnitPrice * x.Quantity) descending
                          select new
                          {
                              g.Key.ProductName,
                              g.Key.Sku,
                              g.Key.ProductVariantId,
                              Units = g.Sum(x => x.Quantity),
                              Revenue = g.Sum(x => x.UnitPrice * x.Quantity)
                          })
            .Take(take)
            .ToListAsync();

        var costs = await GetAverageCostsAsync(rows.Select(r => r.ProductVariantId));
        var scopeLabel = string.IsNullOrWhiteSpace(search) ? "" : $"«{search}» — ";
        var table = new AiTable
        {
            Title = $"{scopeLabel}সর্বোচ্চ বিক্রিত {AiText.Number(rows.Count)}টি প্রোডাক্ট",
            Columns = new() { "#", "প্রোডাক্ট", "SKU", "ইউনিট", "বিক্রি", "ক্রয় খরচ", "লাভ" }
        };

        var totalRevenue = 0m;
        var totalProfit = 0m;
        var comparableProfit = true;

        for (var i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            totalRevenue += r.Revenue;
            var hasCost = costs.TryGetValue(r.ProductVariantId, out var avg) && avg > 0;
            var cost = hasCost ? avg * r.Units : 0m;
            var profit = r.Revenue - cost;
            if (hasCost) totalProfit += profit;
            else comparableProfit = false;

            table.Rows.Add(new List<string>
            {
                AiText.Number(i + 1),
                r.ProductName,
                r.Sku,
                AiText.Number(r.Units),
                AiText.Money(r.Revenue),
                hasCost ? AiText.Money(cost) : "—",
                hasCost ? AiText.Money(profit) : "—"
            });
        }

        table.Footer = rows.Count == 0
            ? "এই সময়ে কোনো পণ্য বিক্রি হয়নি।"
            : $"মোট বিক্রি {AiText.Money(totalRevenue)}" + (comparableProfit ? $" · লাভ {AiText.Money(totalProfit)}" : "");

        var top = rows.FirstOrDefault();
        var headline = top is null
            ? (string.IsNullOrWhiteSpace(search)
                ? $"{rangeLabel}: এই সময়ে কোনো পণ্য বিক্রি হয়নি।"
                : $"{rangeLabel}: «{search}»-এর কোনো বিক্রি এই সময়ে পাওয়া যায়নি।")
            : $"{rangeLabel}: " + (string.IsNullOrWhiteSpace(search) ? "" : $"«{search}»-এর মধ্যে ") +
              $"সবচেয়ে বেশি বিক্রি হয়েছে «{top.ProductName}» — {AiText.Number(top.Units)}টি ইউনিট, {AiText.Money(top.Revenue)}। " +
              $"সেরা {AiText.Number(rows.Count)}টি প্রোডাক্টের মোট বিক্রি {AiText.Money(totalRevenue)}।" +
              (comparableProfit ? $" এদের ক্রয় খরচ বাদে লাভ {AiText.Money(totalProfit)}।" : " কিছু পণ্যের ক্রয় খরচ নেই, তাই লাভের হিসাব আংশিক।");

        return new AiToolResult
        {
            Tool = "GetTopProducts",
            RangeLabel = rangeLabel,
            Headline = headline,
            Table = table,
            RowCount = rows.Count,
            DataJson = JsonSerializer.Serialize(new
            {
                period = rangeLabel,
                products = rows.Select(r => new
                {
                    name = r.ProductName,
                    sku = r.Sku,
                    units = r.Units,
                    revenue = r.Revenue
                }),
                totalRevenue,
                totalProfit = comparableProfit ? totalProfit : (decimal?)null
            }, JsonOptions)
        };
    }

    // ── 2b. Sales for one named product / category ─────────────────────
    public async Task<AiToolResult> GetProductSalesAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel, string search, string? question = null)
    {
        var filter = await ResolveFilterAsync(search);
        if (!filter.Found) return NotFoundResult(search, "GetProductSales", rangeLabel);

        var variantIds = filter.VariantIds;
        var names = filter.ProductNames;

        var variantMeta = await _db.ProductVariants.AsNoTracking()
            .Where(v => filter.ProductIds.Contains(v.ProductId))
            .Select(v => new { v.Id, v.Color, v.Size })
            .ToListAsync();
        var facets = DetectVariantFacets(question, variantMeta.Select(v => (v.Color, v.Size)), search);

        var rows = await (from i in _db.OrderItems.AsNoTracking()
                          join o in _db.Orders.AsNoTracking() on i.OrderId equals o.Id
                          where o.CreatedAt >= fromUtc && o.CreatedAt < toUtcExclusive
                                && o.Status != OrderStatus.Cancelled
                                && (variantIds.Contains(i.ProductVariantId) || names.Contains(i.ProductName))
                          select new
                          {
                              i.OrderId,
                              i.Sku,
                              i.Options,
                              i.ProductVariantId,
                              i.Quantity,
                              i.UnitPrice
                          })
                     .ToListAsync();

        if (facets.HasFilter)
        {
            var matchedIds = variantMeta
                .Where(v => (facets.Colors.Count == 0 || facets.Colors.Any(c => string.Equals((v.Color ?? "").Trim(), c, StringComparison.OrdinalIgnoreCase)))
                            && (facets.Sizes.Count == 0 || facets.Sizes.Any(s => string.Equals((v.Size ?? "").Trim(), s, StringComparison.OrdinalIgnoreCase))))
                .Select(v => v.Id)
                .ToHashSet();
            rows = rows.Where(r => matchedIds.Contains(r.ProductVariantId) || OptionsMatchFacets(r.Options, facets)).ToList();
        }

        var scope = search.Trim();
        var facetPhrase = facets.Phrase; // "কালো (Black) রঙে " / "L সাইজে " / ""
        var tableTitle = facetPhrase.Length == 0
            ? $"«{scope}» — বিক্রির হিসাব"
            : $"«{scope}»-এর {facetPhrase.Trim()} — বিক্রির হিসাব";

        if (!facets.HasFilter && (facets.MissingColor is not null || facets.MissingSize is not null))
        {
            var wanted = facets.MissingColor is not null ? $"«{facets.MissingColor}» রঙ" : $"«{facets.MissingSize}» সাইজ";
            return new AiToolResult
            {
                Tool = "GetProductSales",
                RangeLabel = rangeLabel,
                Headline = $"{rangeLabel}: «{scope}»-এ {wanted}-এর কোনো ভ্যারিয়েন্ট নেই, তাই বিক্রির হিসাব নেই।",
                Table = new AiTable
                {
                    Title = tableTitle,
                    Columns = new() { "ভ্যারিয়েন্ট", "ইউনিট", "বিক্রি", "ক্রয় খরচ", "লাভ" },
                    Footer = "এই রঙ/সাইজে কোনো ভ্যারিয়েন্ট পাওয়া যায়নি।"
                },
                RowCount = 0,
                DataJson = JsonSerializer.Serialize(new
                {
                    period = rangeLabel,
                    product = scope,
                    filters = new { color = facets.MissingColor, size = facets.MissingSize },
                    found = false,
                    unitsSold = 0
                }, JsonOptions)
            };
        }

        var table = new AiTable
        {
            Title = tableTitle,
            Columns = new() { "ভ্যারিয়েন্ট", "ইউনিট", "বিক্রি", "ক্রয় খরচ", "লাভ" }
        };

        if (rows.Count == 0)
        {
            table.Footer = "এই সময়ে কোনো বিক্রি হয়নি।";
            return new AiToolResult
            {
                Tool = "GetProductSales",
                RangeLabel = rangeLabel,
                Headline = facetPhrase.Length == 0
                    ? $"{rangeLabel}: «{scope}»-এর কোনো বিক্রি পাওয়া যায়নি।"
                    : $"{rangeLabel}: «{scope}»-এর {facetPhrase}এই সময়ে কোনো বিক্রি পাওয়া যায়নি।",
                Table = table,
                RowCount = 0,
                DataJson = JsonSerializer.Serialize(new
                {
                    period = rangeLabel,
                    product = scope,
                    filters = facets.Requested ? new { color = facets.Colors, size = facets.Sizes } : null,
                    unitsSold = 0,
                    orders = 0,
                    revenue = 0m,
                    note = "no sales in range"
                }, JsonOptions)
            };
        }

        var orderCount = rows.Select(r => r.OrderId).Distinct().Count();
        var units = rows.Sum(r => r.Quantity);
        var revenue = rows.Sum(r => r.UnitPrice * r.Quantity);

        var byVariant = rows
            .GroupBy(r => new { r.Sku, r.Options, r.ProductVariantId })
            .Select(g => new
            {
                g.Key.Sku,
                g.Key.Options,
                g.Key.ProductVariantId,
                Units = g.Sum(x => x.Quantity),
                Revenue = g.Sum(x => x.UnitPrice * x.Quantity)
            })
            .OrderByDescending(x => x.Units)
            .ThenBy(x => x.Options)
            .ToList();

        var costs = await GetAverageCostsAsync(byVariant.Select(v => v.ProductVariantId));
        var totalCost = 0m;
        var comparable = true;

        foreach (var v in byVariant)
        {
            var hasCost = costs.TryGetValue(v.ProductVariantId, out var avg) && avg > 0;
            var cost = hasCost ? avg * v.Units : 0m;
            if (hasCost) totalCost += cost;
            else comparable = false;

            table.Rows.Add(new List<string>
            {
                string.IsNullOrWhiteSpace(v.Options) ? v.Sku : v.Options,
                AiText.Number(v.Units),
                AiText.Money(v.Revenue),
                hasCost ? AiText.Money(cost) : "—",
                hasCost ? AiText.Money(v.Revenue - cost) : "—"
            });
        }

        var profit = revenue - totalCost;
        table.Footer =
            $"মোট {AiText.Number(orderCount)}টি অর্ডারে {AiText.Number(units)} ইউনিট · বিক্রি {AiText.Money(revenue)}" +
            (comparable ? $" · লাভ {AiText.Money(profit)}" : "");

        var salesSubject = facetPhrase.Length == 0 ? $"«{scope}» " : $"«{scope}»-এর {facetPhrase}";
        var headline =
            $"{rangeLabel}: {salesSubject}মোট {AiText.Number(units)} ইউনিট বিক্রি হয়েছে, " +
            $"{AiText.Number(orderCount)}টি অর্ডারে বিক্রয়মূল্য {AiText.Money(revenue)}।" +
            (comparable
                ? $" ক্রয় খরচ বাদে লাভ {AiText.Money(profit)}।"
                : " কিছু ভ্যারিয়েন্টের ক্রয় খরচ নেই, তাই লাভের হিসাব আংশিক।");

        return new AiToolResult
        {
            Tool = "GetProductSales",
            RangeLabel = rangeLabel,
            Headline = headline,
            Table = table,
            RowCount = table.Rows.Count,
            DataJson = JsonSerializer.Serialize(new
            {
                period = rangeLabel,
                product = scope,
                filters = facets.Requested ? new { color = facets.Colors, size = facets.Sizes, colorLabel = facets.ColorText, sizeLabel = facets.SizeText } : null,
                unitsSold = units,
                orders = orderCount,
                revenue,
                profit = comparable ? profit : (decimal?)null,
                variants = byVariant.Select(v => new
                {
                    options = v.Options,
                    sku = v.Sku,
                    units = v.Units,
                    revenue = v.Revenue
                })
            }, JsonOptions)
        };
    }

    // ── 3. Stock + low stock ────────────────────────────────────────────
    public async Task<AiToolResult> GetStockOverviewAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel, int take = 20, string? search = null, string? question = null)
    {
        take = Math.Clamp(take, 1, 50);
        var searching = !string.IsNullOrWhiteSpace(search);

        CatalogFilter? filter = null;
        if (searching)
        {
            filter = await ResolveFilterAsync(search!);
            if (!filter.Found) return NotFoundResult(search!, "GetStockSnapshot");
        }

        var variantQuery = _db.ProductVariants.AsNoTracking().Where(v => v.IsActive);
        if (filter is not null)
            variantQuery = variantQuery.Where(v => filter.ProductIds.Contains(v.ProductId));

        var variants = await variantQuery
            .Select(v => new
            {
                v.Id,
                v.ProductId,
                v.Sku,
                v.Size,
                v.Color,
                v.StockQuantity,
                v.LowStockThreshold,
                v.Price,
                ProductName = v.Product != null ? v.Product.Name : "—"
            })
            .ToListAsync();

        var costs = await GetAverageCostsAsync(variants.Select(v => v.Id));

        var totalUnits = variants.Sum(v => v.StockQuantity);
        var stockValue = variants.Sum(v => v.StockQuantity * (costs.TryGetValue(v.Id, out var c) ? c : 0m));
        var retailValue = variants.Sum(v => v.StockQuantity * v.Price);
        var low = variants.Where(v => v.StockQuantity > 0 && v.StockQuantity <= v.LowStockThreshold).ToList();
        var outOfStock = variants.Where(v => v.StockQuantity <= 0).ToList();

        // Colour / size asked in the question ("কালো রঙের কত পিস?", "L সাইজে কত?") — filter
        // the variants down to exactly what was asked instead of dumping every colour/size.
        var facets = DetectVariantFacets(question, variants.Select(v => (v.Color, v.Size)), search);
        if (facets.Requested)
        {
            var scopeLabel = string.IsNullOrWhiteSpace(search) ? "সব প্রোডাক্ট" : $"«{search}»";
            var colorText = facets.ColorText;
            var sizeText = facets.SizeText;
            var filterLabel = facets.Phrase.Trim();
            var rangeOut = filterLabel.Length == 0 ? $"{scopeLabel} — বর্তমান স্টক" : $"{scopeLabel} · {filterLabel} — বর্তমান স্টক";

            var scoped = variants;
            if (facets.Colors.Count > 0)
                scoped = scoped.Where(v => facets.Colors.Any(c => string.Equals((v.Color ?? "").Trim(), c, StringComparison.OrdinalIgnoreCase))).ToList();
            if (facets.Sizes.Count > 0)
                scoped = scoped.Where(v => facets.Sizes.Any(s => string.Equals((v.Size ?? "").Trim(), s, StringComparison.OrdinalIgnoreCase))).ToList();

            // 1) The asked colour is not carried here at all: say so and list this product's
            //    real colours — never fall back to the whole catalogue.
            if (facets.MissingColor is not null && facets.Colors.Count == 0)
            {
                var available = variants.Where(v => !string.IsNullOrWhiteSpace(v.Color))
                    .GroupBy(v => v.Color.Trim(), StringComparer.OrdinalIgnoreCase)
                    .Select(g => new
                    {
                        Color = g.Key,
                        Units = g.Sum(x => x.StockQuantity),
                        Sizes = string.Join(", ", g.Select(x => (x.Size ?? "").Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
                    })
                    .OrderByDescending(x => x.Units)
                    .ToList();

                var tableMissing = new AiTable
                {
                    Title = $"{scopeLabel} — উপলব্ধ রঙ",
                    Columns = new() { "রঙ", "মোট পিস", "সাইজ" }
                };
                foreach (var c in available)
                    tableMissing.Rows.Add(new List<string> { ColorLabel(c.Color), AiText.Number(c.Units), c.Sizes.Length == 0 ? "—" : c.Sizes });
                tableMissing.Footer = $"মোট {AiText.Number(available.Count)}টি রঙ";

                var headlineMissing = available.Count == 0
                    ? $"{scopeLabel}-এ «{facets.MissingColor}» রঙের কোনো সক্রিয় ভ্যারিয়েন্ট পাওয়া যায়নি।"
                    : $"{scopeLabel}-এ «{facets.MissingColor}» রঙের কোনো ভ্যারিয়েন্ট নেই। এখানে আছে: " +
                      string.Join(", ", available.Select(c => $"{ColorLabel(c.Color)} — {AiText.Number(c.Units)} পিস")) + "।";

                return new AiToolResult
                {
                    Tool = "GetStockSnapshot",
                    RangeLabel = rangeOut,
                    Headline = headlineMissing,
                    Table = tableMissing,
                    RowCount = 0,
                    DataJson = JsonSerializer.Serialize(new
                    {
                        filter = search,
                        filters = new { color = colorText, size = sizeText, missingColor = facets.MissingColor },
                        found = false,
                        availableColors = available.Select(c => new { color = c.Color, label = ColorLabel(c.Color), units = c.Units, sizes = c.Sizes })
                    }, JsonOptions)
                };
            }

            // 2) The colour exists, but the asked size is not made in it: show the sizes it has.
            if (scoped.Count == 0 || (facets.Sizes.Count == 0 && facets.MissingSize is not null))
            {
                var pool = facets.Colors.Count > 0
                    ? variants.Where(v => facets.Colors.Any(c => string.Equals((v.Color ?? "").Trim(), c, StringComparison.OrdinalIgnoreCase))).ToList()
                    : variants;
                var poolSizes = pool.Select(v => (v.Size ?? "").Trim()).Where(s => s.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var wantedSize = facets.MissingSize ?? (sizeText.Length > 0 ? sizeText : "এই");

                var tableSize = new AiTable
                {
                    Title = $"{scopeLabel}{(colorText.Length > 0 ? " · " + colorText : "")} — উপলব্ধ সাইজ",
                    Columns = new() { "রঙ", "সাইজ", "স্টক" }
                };
                foreach (var v in pool.OrderBy(v => v.Color).ThenBy(v => v.Size))
                    tableSize.Rows.Add(new List<string>
                    {
                        string.IsNullOrWhiteSpace(v.Color) ? "—" : v.Color,
                        string.IsNullOrWhiteSpace(v.Size) ? "—" : v.Size,
                        AiText.Number(v.StockQuantity)
                    });
                tableSize.Footer = $"মোট {AiText.Number(pool.Count)}টি ভ্যারিয়েন্ট, {AiText.Number(pool.Sum(v => v.StockQuantity))} পিস";

                var headlineSize = $"{scopeLabel}-এর {(colorText.Length > 0 ? colorText + " রঙে " : "")}«{wantedSize}» সাইজের কোনো ভ্যারিয়েন্ট নেই। " +
                                   $"{(colorText.Length > 0 ? "এই রঙে" : "এখানে")} আছে: {string.Join(", ", poolSizes)}।";

                return new AiToolResult
                {
                    Tool = "GetStockSnapshot",
                    RangeLabel = rangeOut,
                    Headline = headlineSize,
                    Table = tableSize,
                    RowCount = 0,
                    DataJson = JsonSerializer.Serialize(new
                    {
                        filter = search,
                        filters = new { color = colorText, size = sizeText, missingSize = wantedSize },
                        found = false,
                        availableSizes = poolSizes,
                        variants = pool.OrderBy(v => v.Color).ThenBy(v => v.Size).Select(v => new
                        {
                            name = v.ProductName,
                            sku = v.Sku,
                            size = v.Size,
                            color = v.Color,
                            stock = v.StockQuantity,
                            price = v.Price
                        })
                    }, JsonOptions)
                };
            }

            // 3) Focused answer: only the variants that match the asked colour / size.
            var orderedFocus = scoped
                .OrderBy(v => v.ProductName)
                .ThenBy(v => v.Color)
                .ThenBy(v => v.Size)
                .Take(take)
                .ToList();
            var focusUnits = scoped.Sum(v => v.StockQuantity);
            var focusRetail = scoped.Sum(v => v.StockQuantity * v.Price);
            var focusProducts = scoped.Select(v => v.ProductId).Distinct().Count();

            var tableFocus = new AiTable
            {
                Title = $"{scopeLabel}{(filterLabel.Length == 0 ? "" : " · " + filterLabel)} — স্টক",
                Columns = new() { "প্রোডাক্ট", "SKU", "সাইজ", "কালার", "স্টক", "মূল্য", "অবস্থা" }
            };
            foreach (var v in orderedFocus)
            {
                var status = v.StockQuantity <= 0 ? "শেষ" : v.StockQuantity <= v.LowStockThreshold ? "কম" : "ঠিক আছে";
                tableFocus.Rows.Add(new List<string>
                {
                    v.ProductName,
                    v.Sku,
                    string.IsNullOrWhiteSpace(v.Size) ? "—" : v.Size,
                    string.IsNullOrWhiteSpace(v.Color) ? "—" : v.Color,
                    AiText.Number(v.StockQuantity),
                    AiText.Money(v.Price),
                    status
                });
            }
            tableFocus.Footer = $"মোট {AiText.Number(scoped.Count)}টি ভ্যারিয়েন্ট, {AiText.Number(focusUnits)} পিস · সম্ভাব্য বিক্রয়মূল্য {AiText.Money(focusRetail)}";

            var byColor = scoped
                .GroupBy(v => (v.Color ?? "").Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new
                {
                    Color = g.Key,
                    Units = g.Sum(x => x.StockQuantity),
                    Sizes = g.OrderBy(x => x.Size)
                        .Select(x => $"{(string.IsNullOrWhiteSpace(x.Size) ? "—" : x.Size)}: {AiText.Number(x.StockQuantity)}")
                        .ToList()
                })
                .OrderByDescending(x => x.Units)
                .ToList();

            var prices = scoped.Select(v => v.Price).Distinct().ToList();
            var priceNote = prices.Count == 1 ? $" মূল্য {AiText.Money(prices[0])}।" : "";
            var subject = string.IsNullOrWhiteSpace(search) ? "সব প্রোডাক্টে" : $"{scopeLabel}-এর";
            var colorPart = colorText.Length > 0 ? $"{colorText} রঙে " : "";
            var sizePart = sizeText.Length > 0 ? $"{sizeText} সাইজে " : "";

            string headlineFocus;
            if (facets.Colors.Count > 1 && facets.Sizes.Count == 0)
            {
                var perColor = byColor.Select(c => $"{ColorLabel(c.Color)} রঙে {AiText.Number(c.Units)} পিস" +
                                                   (c.Sizes.Count > 0 ? $" ({string.Join(", ", c.Sizes)})" : ""));
                headlineFocus = $"{subject} {string.Join(", ", perColor)} — মোট {AiText.Number(focusUnits)} পিস।";
            }
            else
            {
                headlineFocus = $"{subject} {colorPart}{sizePart}মোট {AiText.Number(focusUnits)} পিস আছে";
                if (facets.Sizes.Count == 0 && byColor.Count == 1 && byColor[0].Sizes.Count > 0 &&
                    (!string.IsNullOrWhiteSpace(search) || focusProducts == 1))
                    headlineFocus += $" — {string.Join(", ", byColor[0].Sizes)}";
                if (string.IsNullOrWhiteSpace(search))
                {
                    headlineFocus += $" ({AiText.Number(focusProducts)}টি প্রোডাক্ট, {AiText.Number(scoped.Count)}টি ভ্যারিয়েন্ট)।";
                    var topProducts = scoped
                        .GroupBy(v => v.ProductName)
                        .Select(g => new { Name = g.Key, Units = g.Sum(x => x.StockQuantity) })
                        .OrderByDescending(x => x.Units)
                        .Take(3)
                        .ToList();
                    if (topProducts.Count > 0)
                        headlineFocus += $" সবচেয়ে বেশি: {string.Join(", ", topProducts.Select(t => $"{t.Name} — {AiText.Number(t.Units)} পিস"))}।";
                }
                else
                {
                    headlineFocus += "।" + priceNote;
                }
            }

            return new AiToolResult
            {
                Tool = "GetStockSnapshot",
                RangeLabel = rangeOut,
                Headline = headlineFocus,
                Table = tableFocus,
                RowCount = scoped.Count,
                DataJson = JsonSerializer.Serialize(new
                {
                    filter = search,
                    filters = new { color = facets.Colors, size = facets.Sizes, colorLabel = colorText, sizeLabel = sizeText },
                    products = focusProducts,
                    activeVariants = scoped.Count,
                    totalUnits = focusUnits,
                    retailValue = focusRetail,
                    byColor = byColor.Select(c => new { color = c.Color, label = ColorLabel(c.Color), units = c.Units, sizes = c.Sizes }),
                    variants = orderedFocus.Select(v => new
                    {
                        name = v.ProductName,
                        sku = v.Sku,
                        size = v.Size,
                        color = v.Color,
                        stock = v.StockQuantity,
                        price = v.Price,
                        threshold = v.LowStockThreshold
                    })
                }, JsonOptions)
            };
        }

        // When the manager names a product/category, show every matching variant with
        // its stock — not only the low-stock watchlist. This is the "only this item" view.
        if (filter is not null)
        {
            var productCount = variants.Select(v => v.ProductId).Distinct().Count();
            var ordered = variants
                .OrderBy(v => v.ProductName)
                .ThenBy(v => v.Size)
                .ThenBy(v => v.Color)
                .Take(take)
                .ToList();

            var table = new AiTable
            {
                Title = $"«{search}» — স্টক",
                Columns = new() { "প্রোডাক্ট", "SKU", "সাইজ", "কালার", "স্টক", "মূল্য", "স্টক মূল্য", "অবস্থা" }
            };

            foreach (var v in ordered)
            {
                var status = v.StockQuantity <= 0
                    ? "শেষ"
                    : v.StockQuantity <= v.LowStockThreshold ? "কম" : "ঠিক আছে";
                table.Rows.Add(new List<string>
                {
                    v.ProductName,
                    v.Sku,
                    string.IsNullOrWhiteSpace(v.Size) ? "—" : v.Size,
                    string.IsNullOrWhiteSpace(v.Color) ? "—" : v.Color,
                    AiText.Number(v.StockQuantity),
                    AiText.Money(v.Price),
                    AiText.Money(v.StockQuantity * v.Price),
                    status
                });
            }

            table.Footer = $"মোট {AiText.Number(productCount)}টি প্রোডাক্ট, {AiText.Number(variants.Count)}টি ভ্যারিয়েন্ট, {AiText.Number(totalUnits)} ইউনিট";

            var headline = variants.Count == 0
                ? $"«{search}»-এর কোনো সক্রিয় স্টক পাওয়া যায়নি।"
                : $"«{search}»-এ {AiText.Number(productCount)}টি প্রোডাক্ট, {AiText.Number(variants.Count)}টি ভ্যারিয়েন্ট, মোট স্টক {AiText.Number(totalUnits)} ইউনিট। " +
                  $"স্টকের ক্রয়মূল্য {AiText.Money(stockValue)}, সম্ভাব্য বিক্রয়মূল্য {AiText.Money(retailValue)}।" +
                  (low.Count + outOfStock.Count > 0
                      ? $" কম স্টক {AiText.Number(low.Count)}টি, শেষ {AiText.Number(outOfStock.Count)}টি।"
                      : " সব ভ্যারিয়েন্টের স্টক ঠিক আছে।");

            return new AiToolResult
            {
                Tool = "GetStockSnapshot",
                RangeLabel = $"«{search}» — বর্তমান স্টক",
                Headline = headline,
                Table = table,
                RowCount = variants.Count,
                DataJson = JsonSerializer.Serialize(new
                {
                    filter = search,
                    products = productCount,
                    activeVariants = variants.Count,
                    totalUnits,
                    stockValue,
                    retailValue,
                    lowStock = low.Count,
                    outOfStock = outOfStock.Count,
                    variants = ordered.Select(v => new
                    {
                        name = v.ProductName,
                        sku = v.Sku,
                        size = v.Size,
                        color = v.Color,
                        stock = v.StockQuantity,
                        price = v.Price,
                        stockValue = v.StockQuantity * v.Price,
                        threshold = v.LowStockThreshold
                    })
                }, JsonOptions)
            };
        }

        var watch = outOfStock.Concat(low)
            .OrderBy(v => v.StockQuantity)
            .ThenBy(v => v.ProductName)
            .Take(take)
            .ToList();

        var tableAll = new AiTable
        {
            Title = "কম ও শেষ স্টক",
            Columns = new() { "প্রোডাক্ট", "SKU", "সাইজ", "কালার", "স্টক", "থ্রেশহোল্ড", "অবস্থা" }
        };

        foreach (var v in watch)
        {
            tableAll.Rows.Add(new List<string>
            {
                v.ProductName,
                v.Sku,
                string.IsNullOrWhiteSpace(v.Size) ? "—" : v.Size,
                string.IsNullOrWhiteSpace(v.Color) ? "—" : v.Color,
                AiText.Number(v.StockQuantity),
                AiText.Number(v.LowStockThreshold),
                v.StockQuantity <= 0 ? "শেষ" : "কম"
            });
        }

        tableAll.Footer = watch.Count == 0 ? "সব সক্রিয় ভ্যারিয়েন্টের স্টক ঠিক আছে।" : $"মোট {AiText.Number(low.Count)}টি কম স্টক, {AiText.Number(outOfStock.Count)}টি শেষ";

        var headlineAll = $"বর্তমান স্টক: সক্রিয় {AiText.Number(variants.Count)}টি ভ্যারিয়েন্টে মোট স্টক {AiText.Number(totalUnits)} ইউনিট। " +
                       $"স্টকের ক্রয়মূল্য {AiText.Money(stockValue)}, সম্ভাব্য বিক্রয়মূল্য {AiText.Money(retailValue)}। " +
                       $"কম স্টক {AiText.Number(low.Count)}টি, শেষ হয়ে গেছে {AiText.Number(outOfStock.Count)}টি।" +
                       (watch.Count > 0 ? $" আগে রিঅর্ডার দরকার: {string.Join(", ", watch.Take(3).Select(v => v.ProductName))}।" : "");

        return new AiToolResult
        {
            Tool = "GetStockSnapshot",
            RangeLabel = "বর্তমান স্টক",
            Headline = headlineAll,
            Table = tableAll,
            RowCount = watch.Count,
            DataJson = JsonSerializer.Serialize(new
            {
                period = "বর্তমান স্টক",
                activeVariants = variants.Count,
                totalUnits,
                stockValue,
                retailValue,
                lowStock = low.Count,
                outOfStock = outOfStock.Count,
                reorderFirst = watch.Take(10).Select(v => new
                {
                    name = v.ProductName,
                    sku = v.Sku,
                    size = v.Size,
                    color = v.Color,
                    stock = v.StockQuantity,
                    threshold = v.LowStockThreshold
                })
            }, JsonOptions)
        };
    }

    // ── 4. Payment mix ──────────────────────────────────────────────────
    public async Task<AiToolResult> GetPaymentMixAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel)
    {
        var rows = await _db.Payments.AsNoTracking()
            .Where(p => p.PaidAt >= fromUtc && p.PaidAt < toUtcExclusive)
            .GroupBy(p => p.Method)
            .Select(g => new
            {
                Method = g.Key,
                Payments = g.Count(),
                Amount = g.Sum(x => x.Amount)
            })
            .ToListAsync();

        var total = rows.Sum(r => r.Amount);
        var ordered = rows.OrderByDescending(r => r.Amount).ToList();

        var table = new AiTable
        {
            Title = "পেমেন্ট মাধ্যম অনুযায়ী আদায়",
            Columns = new() { "মাধ্যম", "পেমেন্ট", "আদায়", "অংশ" }
        };

        foreach (var r in ordered)
        {
            var share = total > 0 ? (double)(r.Amount / total) * 100 : 0;
            table.Rows.Add(new List<string>
            {
                MethodLabel(r.Method),
                AiText.Number(r.Payments),
                AiText.Money(r.Amount),
                AiText.Percent(share)
            });
        }

        var topMethod = ordered.FirstOrDefault();
        var headline = total == 0
            ? $"{rangeLabel}: এই সময়ে কোনো পেমেন্ট আদায় হয়নি।"
            : $"{rangeLabel}: মোট আদায় {AiText.Money(total)}, পেমেন্ট {AiText.Number(rows.Sum(r => r.Payments))}টি। " +
              (topMethod is null ? "" : $"সবচেয়ে বেশি {MethodLabel(topMethod.Method)} — {AiText.Money(topMethod.Amount)} ({(total > 0 ? AiText.Percent((double)(topMethod.Amount / total) * 100) : "0%")})।");

        return new AiToolResult
        {
            Tool = "GetPaymentMix",
            RangeLabel = rangeLabel,
            Headline = headline,
            Table = table,
            RowCount = rows.Count,
            DataJson = JsonSerializer.Serialize(new
            {
                period = rangeLabel,
                totalCollected = total,
                paymentCount = rows.Sum(r => r.Payments),
                methods = ordered.Select(r => new
                {
                    method = MethodLabel(r.Method),
                    count = r.Payments,
                    amount = r.Amount,
                    sharePercent = total > 0 ? Math.Round((double)(r.Amount / total) * 100, 1) : 0
                })
            }, JsonOptions)
        };
    }

    // ── 5. Order trend ──────────────────────────────────────────────────
    public async Task<AiToolResult> GetOrderTrendAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel)
    {
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= fromUtc && o.CreatedAt < toUtcExclusive)
            .Select(o => new { o.Status, o.CreatedAt, o.TotalAmount })
            .ToListAsync();

        var byDay = orders
            .GroupBy(o => Local(o.CreatedAt).Date)
            .OrderBy(g => g.Key)
            .Select(g => new
            {
                Day = g.Key,
                Orders = g.Count(),
                Cancelled = g.Count(x => x.Status == OrderStatus.Cancelled),
                Revenue = g.Where(x => x.Status != OrderStatus.Cancelled).Sum(x => x.TotalAmount)
            })
            .ToList();

        var table = new AiTable
        {
            Title = "দিন অনুযায়ী অর্ডার",
            Columns = new() { "তারিখ", "অর্ডার", "বাতিল", "বিক্রি" }
        };

        foreach (var d in byDay.TakeLast(20))
        {
            table.Rows.Add(new List<string>
            {
                AiText.Date(d.Day),
                AiText.Number(d.Orders),
                AiText.Number(d.Cancelled),
                AiText.Money(d.Revenue)
            });
        }

        var totalOrders = orders.Count;
        var totalCancelled = orders.Count(o => o.Status == OrderStatus.Cancelled);
        var best = byDay.Where(d => d.Orders > 0).OrderByDescending(d => d.Orders).FirstOrDefault();

        var headline = totalOrders == 0
            ? $"{rangeLabel}: কোনো অর্ডার নেই।"
            : $"{rangeLabel}: মোট {AiText.Number(totalOrders)}টি অর্ডার (বাতিল {AiText.Number(totalCancelled)}টি)। " +
              (best is null ? "" : $"সবচেয়ে ব্যস্ত দিন {AiText.Date(best.Day)} — {AiText.Number(best.Orders)}টি অর্ডার।");

        return new AiToolResult
        {
            Tool = "GetOrderTrend",
            RangeLabel = rangeLabel,
            Headline = headline,
            Table = table,
            RowCount = totalOrders,
            DataJson = JsonSerializer.Serialize(new
            {
                period = rangeLabel,
                totalOrders,
                totalCancelled,
                daily = byDay.Select(d => new { date = d.Day.ToString("yyyy-MM-dd"), orders = d.Orders, cancelled = d.Cancelled, revenue = d.Revenue })
            }, JsonOptions)
        };
    }

    // ── 6. Current order status + today's packing/shipping ──────────────
    public async Task<AiToolResult> GetOrderStatusSummaryAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel)
    {
        // Snapshot of where every order is right now.
        var orders = await _db.Orders.AsNoTracking()
            .Select(o => new { o.Id, o.Status })
            .ToListAsync();

        var current = Enum.GetValues<OrderStatus>()
            .ToDictionary(s => s, s => orders.Count(o => o.Status == s));

        // Real timeline events inside the chosen window (Bangladesh time).
        var events = await _db.OrderStatusEvents.AsNoTracking()
            .Where(e => e.CreatedAt >= fromUtc && e.CreatedAt < toUtcExclusive)
            .Select(e => new { e.OrderId, e.Status })
            .ToListAsync();

        var moved = events
            .GroupBy(e => e.Status)
            .ToDictionary(g => g.Key, g => g.Select(x => x.OrderId).Distinct().ToList());

        List<int> Ids(OrderStatus status) =>
            moved.TryGetValue(status, out var list) ? list : new List<int>();

        var packedIds = Ids(OrderStatus.Packed);
        var shippedIds = Ids(OrderStatus.Shipped);
        var deliveredIds = Ids(OrderStatus.Delivered);

        async Task<int> UnitsAsync(List<int> ids)
        {
            if (ids.Count == 0) return 0;
            return await _db.OrderItems.AsNoTracking()
                .Where(i => ids.Contains(i.OrderId))
                .SumAsync(i => (int?)i.Quantity) ?? 0;
        }

        var packedUnits = await UnitsAsync(packedIds);
        var shippedUnits = await UnitsAsync(shippedIds);
        var deliveredUnits = await UnitsAsync(deliveredIds);

        var table = new AiTable
        {
            Title = "অর্ডার স্ট্যাটাস ও প্যাকিং/শিপিং",
            Columns = new() { "ধরন", "স্ট্যাটাস", "অর্ডার", "ইউনিট" }
        };

        foreach (var status in new[]
                 {
                     OrderStatus.Pending, OrderStatus.Confirmed, OrderStatus.Packed,
                     OrderStatus.ReadyForPickup, OrderStatus.Shipped, OrderStatus.Delivered,
                     OrderStatus.Cancelled
                 })
        {
            table.Rows.Add(new List<string>
            {
                "বর্তমান", StatusLabel(status), AiText.Number(current[status]), "—"
            });
        }

        void Movement(string label, List<int> ids, int units) =>
            table.Rows.Add(new List<string>
            {
                rangeLabel, label, AiText.Number(ids.Count), AiText.Number(units)
            });

        Movement("প্যাক হয়েছে", packedIds, packedUnits);
        Movement("শিপ হয়েছে", shippedIds, shippedUnits);
        Movement("ডেলিভার হয়েছে", deliveredIds, deliveredUnits);

        table.Footer =
            $"বর্তমান মোট {AiText.Number(orders.Count)}টি অর্ডার · {rangeLabel}-এ প্যাক {AiText.Number(packedIds.Count)}টি, " +
            $"শিপ {AiText.Number(shippedIds.Count)}টি, ডেলিভার {AiText.Number(deliveredIds.Count)}টি";

        var headline =
            $"বর্তমান অর্ডার: পেন্ডিং {AiText.Number(current[OrderStatus.Pending])}, " +
            $"কনফার্মড {AiText.Number(current[OrderStatus.Confirmed])}, " +
            $"ডেলিভারির জন্য প্রস্তুত (প্যাকড) {AiText.Number(current[OrderStatus.Packed])}, " +
            $"পিকআপের অপেক্ষায় {AiText.Number(current[OrderStatus.ReadyForPickup])}, " +
            $"শিপড {AiText.Number(current[OrderStatus.Shipped])}, " +
            $"ডেলিভারড {AiText.Number(current[OrderStatus.Delivered])}। " +
            $"{rangeLabel}-এ প্যাক হয়েছে {AiText.Number(packedIds.Count)}টি অর্ডার ({AiText.Number(packedUnits)} ইউনিট), " +
            $"শিপ হয়েছে {AiText.Number(shippedIds.Count)}টি অর্ডার ({AiText.Number(shippedUnits)} ইউনিট), " +
            $"ডেলিভার হয়েছে {AiText.Number(deliveredIds.Count)}টি অর্ডার।";

        return new AiToolResult
        {
            Tool = "GetOrderStatusSummary",
            RangeLabel = rangeLabel,
            Headline = headline,
            Table = table,
            RowCount = table.Rows.Count,
            DataJson = JsonSerializer.Serialize(new
            {
                period = rangeLabel,
                // Where every order is right now. Use for "এখন কত অর্ডার …" questions.
                currentStatusCounts = new
                {
                    pending = current[OrderStatus.Pending],
                    confirmed = current[OrderStatus.Confirmed],
                    readyForDeliveryPacked = current[OrderStatus.Packed],
                    awaitingPickup = current[OrderStatus.ReadyForPickup],
                    shipped = current[OrderStatus.Shipped],
                    delivered = current[OrderStatus.Delivered],
                    cancelled = current[OrderStatus.Cancelled],
                    total = orders.Count
                },
                // Status changes that actually happened inside the chosen period.
                // Use for "আজকে/এই মাসে কত প্যাক/শিপ/ডেলিভার হলো" questions.
                movementInRange = new
                {
                    packedOrders = packedIds.Count,
                    packedUnits,
                    shippedOrders = shippedIds.Count,
                    shippedUnits,
                    deliveredOrders = deliveredIds.Count,
                    deliveredUnits
                }
            }, JsonOptions)
        };
    }

    // ── 7. Customer cohorts (aggregate only) ────────────────────────────
    public async Task<AiToolResult> GetCustomerSummaryAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel)
    {
        var newCustomers = await _db.Customers.AsNoTracking()
            .CountAsync(c => c.CreatedAt >= fromUtc && c.CreatedAt < toUtcExclusive);

        var activeCustomers = await _db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= fromUtc && o.CreatedAt < toUtcExclusive && o.Status != OrderStatus.Cancelled)
            .Select(o => o.CustomerId)
            .Distinct()
            .CountAsync();

        var repeatWindow = DateTime.UtcNow.AddDays(-90);
        var repeatCustomers = await _db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= repeatWindow && o.Status != OrderStatus.Cancelled)
            .GroupBy(o => o.CustomerId)
            .Where(g => g.Count() >= 2)
            .CountAsync();

        var totalCustomers = await _db.Customers.AsNoTracking().CountAsync();

        var table = new AiTable
        {
            Title = "কাস্টমার সারাংশ",
            Columns = new() { "সূচক", "সংখ্যা" },
            Rows = new()
            {
                new() { "মোট কাস্টমার", AiText.Number(totalCustomers) },
                new() { "নতুন কাস্টমার (এই সময়ে)", AiText.Number(newCustomers) },
                new() { "অর্ডার দেওয়া কাস্টমার", AiText.Number(activeCustomers) },
                new() { "রিপিট কাস্টমার (শেষ ৯০ দিনে ২+ অর্ডার)", AiText.Number(repeatCustomers) }
            },
            Footer = "ব্যক্তিগত নাম, ফোন বা ঠিকানা দেখানো হয় না — শুধু সংখ্যা।"
        };

        var headline = $"{rangeLabel}: মোট কাস্টমার {AiText.Number(totalCustomers)} জনের মধ্যে এই সময়ে নতুন {AiText.Number(newCustomers)} জন, " +
                       $"অর্ডার দিয়েছেন {AiText.Number(activeCustomers)} জন। শেষ ৯০ দিনে রিপিট কাস্টমার {AiText.Number(repeatCustomers)} জন।";

        return new AiToolResult
        {
            Tool = "GetCustomerCohorts",
            RangeLabel = rangeLabel,
            Headline = headline,
            Table = table,
            RowCount = 4,
            DataJson = JsonSerializer.Serialize(new
            {
                period = rangeLabel,
                totalCustomers,
                newCustomers,
                activeCustomers,
                repeatCustomers90Days = repeatCustomers
            }, JsonOptions)
        };
    }

    // ── 8. Search trends ────────────────────────────────────────────────
    public async Task<AiToolResult> GetSearchTrendsAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel, int take = 10)
    {
        take = Math.Clamp(take, 1, 25);

        var logs = await _db.SearchLogs.AsNoTracking()
            .Where(s => s.CreatedAt >= fromUtc && s.CreatedAt < toUtcExclusive)
            .Select(s => new { s.Term, s.ResultCount, s.WasFuzzy })
            .ToListAsync();

        var grouped = logs
            .Where(l => !string.IsNullOrWhiteSpace(l.Term))
            .GroupBy(l => l.Term.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                Term = g.Key,
                Count = g.Count(),
                Zero = g.Count(x => x.ResultCount <= 0),
                AvgResults = Math.Round(g.Average(x => x.ResultCount), 1)
            })
            .OrderByDescending(g => g.Count)
            .Take(take)
            .ToList();

        var zeroResult = logs.Count(l => l.ResultCount <= 0);
        var fuzzy = logs.Count(l => l.WasFuzzy);

        var table = new AiTable
        {
            Title = "জনপ্রিয় সার্চ",
            Columns = new() { "সার্চ শব্দ", "সংখ্যা", "ফল নেই", "গড় ফল" }
        };

        foreach (var g in grouped)
        {
            table.Rows.Add(new List<string>
            {
                g.Term,
                AiText.Number(g.Count),
                AiText.Number(g.Zero),
                AiText.Bn(g.AvgResults.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture))
            });
        }

        var top = grouped.FirstOrDefault();
        var headline = logs.Count == 0
            ? $"{rangeLabel}: কোনো সার্চ রেকর্ড নেই।"
            : $"{rangeLabel}: মোট {AiText.Number(logs.Count)}টি সার্চ, {AiText.Number(zeroResult)}টিতে কোনো ফল পাওয়া যায়নি, " +
              $"{AiText.Number(fuzzy)}টি টাইপো-সহনশীল সার্চে ফলেছে।" +
              (top is null ? "" : $" সবচেয়ে বেশি খোঁজা হয়েছে «{top.Term}» ({AiText.Number(top.Count)} বার)।");

        return new AiToolResult
        {
            Tool = "GetSearchTrends",
            RangeLabel = rangeLabel,
            Headline = headline,
            Table = table,
            RowCount = logs.Count,
            DataJson = JsonSerializer.Serialize(new
            {
                period = rangeLabel,
                totalSearches = logs.Count,
                zeroResultSearches = zeroResult,
                fuzzySearches = fuzzy,
                topTerms = grouped.Select(g => new { term = g.Term, count = g.Count, zeroResults = g.Zero })
            }, JsonOptions)
        };
    }

    // ── 9. Cancellations ────────────────────────────────────────────────
    public async Task<AiToolResult> GetCancellationsAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel)
    {
        var orders = await _db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= fromUtc && o.CreatedAt < toUtcExclusive)
            .Select(o => new { o.Status, o.TotalAmount, o.CreatedAt })
            .ToListAsync();

        var cancelled = orders.Where(o => o.Status == OrderStatus.Cancelled).ToList();
        var total = orders.Count;
        var rate = total > 0 ? (double)cancelled.Count / total * 100 : 0;

        var byDay = cancelled
            .GroupBy(o => Local(o.CreatedAt).Date)
            .OrderBy(g => g.Key)
            .Select(g => new
            {
                Day = g.Key,
                Count = g.Count(),
                Value = g.Sum(x => x.TotalAmount)
            })
            .ToList();

        var table = new AiTable
        {
            Title = "দিন অনুযায়ী বাতিল",
            Columns = new() { "তারিখ", "বাতিল অর্ডার", "মূল্য" }
        };

        foreach (var d in byDay)
        {
            table.Rows.Add(new List<string>
            {
                AiText.Date(d.Day),
                AiText.Number(d.Count),
                AiText.Money(d.Value)
            });
        }

        table.Footer = cancelled.Count == 0 ? "এই সময়ে কোনো অর্ডার বাতিল হয়নি।" : $"মোট বাতিল {AiText.Number(cancelled.Count)}টি";

        var headline = total == 0
            ? $"{rangeLabel}: কোনো অর্ডার নেই।"
            : $"{rangeLabel}: মোট {AiText.Number(total)}টি অর্ডারের মধ্যে {AiText.Number(cancelled.Count)}টি বাতিল — হার {AiText.Percent(rate)}। " +
              $"বাতিল অর্ডারের মোট মূল্য {AiText.Money(cancelled.Sum(o => o.TotalAmount))} (আয়ের হিসাবে ধরা হয়নি)।";

        return new AiToolResult
        {
            Tool = "GetCancellations",
            RangeLabel = rangeLabel,
            Headline = headline,
            Table = table,
            RowCount = cancelled.Count,
            DataJson = JsonSerializer.Serialize(new
            {
                period = rangeLabel,
                totalOrders = total,
                cancelledOrders = cancelled.Count,
                cancellationRatePercent = Math.Round(rate, 1),
                cancelledValue = cancelled.Sum(o => o.TotalAmount),
                daily = byDay.Select(d => new { date = d.Day.ToString("yyyy-MM-dd"), count = d.Count, value = d.Value })
            }, JsonOptions)
        };
    }

    private async Task<Dictionary<int, decimal>> GetAverageCostsAsync(IEnumerable<int> variantIds)
    {
        var ids = variantIds.Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, decimal>();

        var rows = await _db.PurchaseItems.AsNoTracking()
            .Where(p => ids.Contains(p.ProductVariantId))
            .GroupBy(p => p.ProductVariantId)
            .Select(g => new
            {
                VariantId = g.Key,
                Quantity = g.Sum(x => x.Quantity),
                Cost = g.Sum(x => x.UnitCost * x.Quantity)
            })
            .ToListAsync();

        return rows
            .Where(r => r.Quantity > 0 && r.Cost > 0)
            .ToDictionary(r => r.VariantId, r => Math.Round(r.Cost / r.Quantity, 2));
    }
}
