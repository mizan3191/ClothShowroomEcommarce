using System.Text.Json;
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
    public async Task<AiToolResult> GetProductSalesAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel, string search)
    {
        var filter = await ResolveFilterAsync(search);
        if (!filter.Found) return NotFoundResult(search, "GetProductSales", rangeLabel);

        var variantIds = filter.VariantIds;
        var names = filter.ProductNames;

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

        var scope = search.Trim();
        var table = new AiTable
        {
            Title = $"«{scope}» — বিক্রির হিসাব",
            Columns = new() { "ভ্যারিয়েন্ট", "ইউনিট", "বিক্রি", "ক্রয় খরচ", "লাভ" }
        };

        if (rows.Count == 0)
        {
            table.Footer = "এই সময়ে কোনো বিক্রি হয়নি।";
            return new AiToolResult
            {
                Tool = "GetProductSales",
                RangeLabel = rangeLabel,
                Headline = $"{rangeLabel}: «{scope}»-এর কোনো বিক্রি পাওয়া যায়নি।",
                Table = table,
                RowCount = 0,
                DataJson = JsonSerializer.Serialize(new
                {
                    period = rangeLabel,
                    product = scope,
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

        var headline =
            $"{rangeLabel}: «{scope}» মোট {AiText.Number(units)} ইউনিট বিক্রি হয়েছে, " +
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
    public async Task<AiToolResult> GetStockOverviewAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel, int take = 20, string? search = null)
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
