namespace ClothShowroom.Domain.Security;

/// <summary>
/// Central catalogue of staff workspace pages that can be granted per user.
/// Stored on <see cref="Entities.AppUser.AllowedPages"/> as a comma separated key list,
/// or <see cref="All"/> for unrestricted access.
/// </summary>
public static class StaffPages
{
    public const string All = "*";
    public const string ClaimType = "page";

    public const string Dashboard = "dashboard";
    public const string OnlineOrders = "online-orders";
    public const string CounterOrders = "counter-orders";
    public const string Pos = "pos";
    public const string Chat = "chat";
    public const string Insights = "insights";
    public const string AiAnalysis = "ai-analysis";
    public const string ShowroomInfo = "showroom-info";
    public const string Products = "products";
    public const string BarcodeLabels = "barcode-labels";
    public const string ProductStock = "product-stock";
    public const string Categories = "categories";
    public const string Suppliers = "suppliers";
    public const string Purchases = "purchases";
    public const string StockHistory = "stock-history";
    public const string Customers = "customers";
    public const string Payments = "payments";
    public const string AuditLog = "audit-log";
    public const string ErrorLog = "error-log";
    public const string Users = "users";
    public const string Widgets = "widgets";

    public sealed record PageDef(string Key, string Label, string Description, string Group, string Path, bool AdminOnly = false);

    public static readonly IReadOnlyList<PageDef> Definitions = new[]
    {
        new PageDef(Dashboard, "Dashboard", "Revenue, orders and showroom activity at a glance.", "Overview", "/admin"),
        new PageDef(OnlineOrders, "Online Orders", "Storefront orders, delivery status and follow-up.", "Orders", "/admin/online-orders"),
        new PageDef(CounterOrders, "Counter Orders", "Walk-in and showroom counter orders.", "Orders", "/admin/counter-orders"),
        new PageDef(Pos, "New Counter Sale", "Create a counter sale at the till.", "Orders", "/admin/pos"),
        new PageDef(Chat, "Live Chat", "Answer storefront visitors in real time.", "Engage", "/admin/chat"),
        new PageDef(Insights, "Customer Insights", "Search demand, abandoned carts and customer areas.", "Engage", "/admin/insights"),
        new PageDef(AiAnalysis, "AI Analysis", "Ask in Bangla about sales, stock, orders and customers. Read-only — never changes data.", "Engage", "/admin/ai-analysis"),
        new PageDef(ShowroomInfo, "Showroom Info", "Footer contact details and the home page showroom section, including its image.", "Engage", "/admin/showroom-info"),
        new PageDef(Products, "Products", "Catalog, variants and stock levels.", "Catalog", "/admin/products"),
        new PageDef(BarcodeLabels, "Barcode Labels", "Print scannable size and colour wise barcode labels for products.", "Catalog", "/admin/barcode-labels"),
        new PageDef(ProductStock, "Stock & Profit", "Buy price, sell price, sold revenue and realised profit for every product.", "Catalog", "/admin/product-stock"),
        new PageDef(Categories, "Categories", "Collections and subcategories.", "Catalog", "/admin/categories"),
        new PageDef(Suppliers, "Suppliers", "Supplier directory and purchase totals.", "Inventory", "/admin/suppliers"),
        new PageDef(Purchases, "Purchases", "Buy stock from suppliers and view purchase history.", "Inventory", "/admin/purchases"),
        new PageDef(StockHistory, "Stock History", "Size and colour wise stock-in and stock-out ledger.", "Inventory", "/admin/stock-history"),
        new PageDef(Customers, "Customers", "Customer records and order history.", "People", "/admin/customers"),
        new PageDef(Payments, "Payments", "Payment ledger and collection status.", "Money", "/admin/payments"),
        new PageDef(AuditLog, "Audit Log", "Track staff actions and record changes.", "Admin", "/admin/audit-logs"),
        new PageDef(ErrorLog, "Error Logs", "Application errors captured for troubleshooting.", "Admin", "/admin/error-logs"),
        new PageDef(Users, "Users & Roles", "Staff accounts and page permissions.", "Access", "/admin/users", AdminOnly: true),
        new PageDef(Widgets, "Dashboard Widgets", "Assign dashboard widgets per staff member and control their order.", "Access", "/admin/widgets", AdminOnly: true)
    };

    /// <summary>Pages that can be granted to non-admin staff from the user editor.</summary>
    public static IEnumerable<PageDef> Selectable => Definitions.Where(d => !d.AdminOnly);

    public static string[] AllKeys() => Definitions.Select(d => d.Key).ToArray();

    public static string[] DefaultsFor(string? role) => role switch
    {
        "Manager" => new[]
        {
            Dashboard, OnlineOrders, CounterOrders, Pos, Chat, Insights, AiAnalysis, ShowroomInfo, Products, BarcodeLabels, ProductStock, Categories, Suppliers, Purchases, StockHistory, Customers, Payments
        },
        "Cashier" => new[] { Dashboard, CounterOrders, Pos, Chat },
        _ => Array.Empty<string>()
    };

    public static string Serialize(IEnumerable<string>? keys)
    {
        var valid = new HashSet<string>(AllKeys(), StringComparer.OrdinalIgnoreCase);
        var list = (keys ?? Enumerable.Empty<string>())
            .Where(k => !string.IsNullOrWhiteSpace(k) && valid.Contains(k))
            .Select(k => k.Trim().ToLowerInvariant())
            .Distinct()
            .ToArray();
        return list.Length == 0 ? "" : string.Join(",", list);
    }

    public static string[] Parse(string? allowedPages)
    {
        if (string.Equals(allowedPages?.Trim(), All, StringComparison.Ordinal))
            return AllKeys();
        if (string.IsNullOrWhiteSpace(allowedPages))
            return Array.Empty<string>();

        var valid = new HashSet<string>(AllKeys(), StringComparer.OrdinalIgnoreCase);
        return allowedPages
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(valid.Contains)
            .Select(k => k.ToLowerInvariant())
            .Distinct()
            .ToArray();
    }

    public static bool Includes(string? allowedPages, string key) =>
        string.Equals(allowedPages?.Trim(), All, StringComparison.Ordinal) ||
        Parse(allowedPages).Contains(key, StringComparer.OrdinalIgnoreCase);

    /// <summary>First accessible page for a freshly signed-in user.</summary>
    public static string FirstPathFor(string? role, string? allowedPages)
    {
        if (role == "Admin") return "/admin";

        var granted = new HashSet<string>(Parse(allowedPages), StringComparer.OrdinalIgnoreCase);
        foreach (var def in Definitions)
        {
            if (!def.AdminOnly && granted.Contains(def.Key)) return def.Path;
        }
        return "/access-denied";
    }

    /// <summary>
    /// Maps a request path to the page key(s) that may open it.
    /// Multiple keys mean "any one of these is enough".
    /// </summary>
    public static string[] KeysForPath(string? path)
    {
        var p = (path ?? "").Trim();
        if (p.Length > 1) p = p.TrimEnd('/');
        p = p.ToLowerInvariant();

        if (p is "/admin" or "/admin/") return new[] { Dashboard };
        if (p.StartsWith("/admin/product-stock")) return new[] { ProductStock, Products };
        if (p.StartsWith("/admin/barcode-labels")) return new[] { BarcodeLabels, Products };
        if (p.StartsWith("/admin/products")) return new[] { Products };
        if (p is "/admin/orders" or "/admin/online-orders") return new[] { OnlineOrders };
        if (p is "/admin/counter-orders") return new[] { CounterOrders };
        if (p.StartsWith("/admin/order/")) return new[] { OnlineOrders, CounterOrders };
        if (p is "/admin/pos") return new[] { Pos };
        if (p is "/admin/chat") return new[] { Chat };
        if (p is "/admin/insights") return new[] { Insights };
        if (p is "/admin/ai-analysis") return new[] { AiAnalysis };
        if (p is "/admin/showroom-info") return new[] { ShowroomInfo };
        if (p is "/admin/categories") return new[] { Categories };
        if (p.StartsWith("/admin/suppliers")) return new[] { Suppliers };
        if (p.StartsWith("/admin/purchase-invoice")) return new[] { Purchases };
        if (p.StartsWith("/admin/purchases")) return new[] { Purchases };
        if (p.StartsWith("/admin/stock-history")) return new[] { StockHistory };
        if (p is "/admin/customers") return new[] { Customers };
        if (p is "/admin/payments") return new[] { Payments };
        if (p is "/admin/audit-logs" or "/adm/auditloglist") return new[] { AuditLog };
        if (p is "/admin/error-logs" or "/adm/errorloglist") return new[] { ErrorLog };
        if (p is "/admin/users") return new[] { Users };
        if (p.StartsWith("/admin/widgets")) return new[] { Widgets };
        return Array.Empty<string>();
    }
}
