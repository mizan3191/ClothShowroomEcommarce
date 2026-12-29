using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace ClothShowroom.Domain.Widgets;

/// <summary>
/// Per-user dashboard widget assignment stored in dbo.Widgets.
/// Mirrors the widget architecture used in the Diagnostic Management System.
/// </summary>
public class Widget
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public WidgetComponents WidgetComponentId { get; set; }
    public WidgetType WidgetType { get; set; }
    public int WidgetOrder { get; set; }
}

/// <summary>
/// Each enum name matches its Blazor component class name inside
/// ClothShowroom.Web.Components.Widgets (e.g. TodayRevenueStatWidget.razor).
/// The registry resolves the enum value to that component at render time.
/// </summary>
public enum WidgetComponents
{
    [Display(GroupName = "Overview", Name = "Today's Revenue (Stat Card)"), Category("Admin,Manager")]
    TodayRevenueStatWidget = 1,

    [Display(GroupName = "Finance", Name = "Total Revenue (Stat Card)"), Category("Admin,Manager")]
    TotalRevenueStatWidget = 2,

    [Display(GroupName = "Orders", Name = "Orders Today (Stat Card)"), Category("Admin,Manager,Cashier")]
    TodayOrdersStatWidget = 3,

    [Display(GroupName = "Orders", Name = "Active Orders (Stat Card)"), Category("Admin,Manager,Cashier")]
    ActiveOrdersStatWidget = 4,

    [Display(GroupName = "Orders", Name = "Online Orders (Stat Card)"), Category("Admin,Manager")]
    OnlineOrdersStatWidget = 5,

    [Display(GroupName = "Orders", Name = "Counter Orders (Stat Card)"), Category("Admin,Manager,Cashier")]
    CounterOrdersStatWidget = 6,

    [Display(GroupName = "Catalog", Name = "Catalog (Stat Card)"), Category("Admin,Manager")]
    CatalogStatWidget = 7,

    [Display(GroupName = "Customers", Name = "Customers (Stat Card)"), Category("Admin,Manager")]
    CustomersStatWidget = 8,

    [Display(GroupName = "Inventory", Name = "Low Stock Alert (Stat Card)"), Category("Admin,Manager")]
    LowStockStatWidget = 9,

    [Display(GroupName = "Cashier", Name = "My Sales Today (Stat Card)"), Category("Admin,Manager,Cashier")]
    MySalesTodayStatWidget = 10,

    [Display(GroupName = "Shortcuts", Name = "Quick Actions"), Category("Admin,Manager,Cashier")]
    QuickActionsWidget = 11,

    [Display(GroupName = "Analytics", Name = "Revenue Last 7 Days (Chart)"), Category("Admin,Manager")]
    RevenueLast7ChartWidget = 12,

    [Display(GroupName = "Catalog", Name = "Top Products (List)"), Category("Admin,Manager")]
    TopProductsWidget = 13,

    [Display(GroupName = "Orders", Name = "Recent Orders (Table)"), Category("Admin,Manager,Cashier")]
    RecentOrdersWidget = 14,

    [Display(GroupName = "Inventory", Name = "Low Stock Alerts (List)"), Category("Admin,Manager")]
    LowStockListWidget = 15
}

public enum WidgetType
{
    [Display(Name = "Essential", GroupName = "#1e3a32")]
    Essentials = 0,

    [Display(Name = "Alert", GroupName = "#b42318")]
    Alert = 1,

    [Display(Name = "Notification", GroupName = "#a4620a")]
    Notification = 2
}

public static class WidgetExtensions
{
    public static string GetDisplayName(this WidgetComponents widget)
    {
        var member = typeof(WidgetComponents).GetField(widget.ToString());
        return member?.GetCustomAttribute<DisplayAttribute>()?.Name ?? widget.ToString();
    }

    public static string GetGroupName(this WidgetComponents widget)
    {
        var member = typeof(WidgetComponents).GetField(widget.ToString());
        return member?.GetCustomAttribute<DisplayAttribute>()?.GroupName ?? "General";
    }

    /// <summary>Comma separated roles this widget is designed for (from [Category]).</summary>
    public static string GetRoles(this WidgetComponents widget)
    {
        var member = typeof(WidgetComponents).GetField(widget.ToString());
        return member?.GetCustomAttribute<CategoryAttribute>()?.Category ?? "";
    }

    public static string GetDisplayName(this WidgetType type)
    {
        var member = typeof(WidgetType).GetField(type.ToString());
        return member?.GetCustomAttribute<DisplayAttribute>()?.Name ?? type.ToString();
    }

    public static string GetColor(this WidgetType type)
    {
        var member = typeof(WidgetType).GetField(type.ToString());
        return member?.GetCustomAttribute<DisplayAttribute>()?.GroupName ?? "#1e3a32";
    }

    /// <summary>True when the widget renders data scoped to the signed-in user (e.g. "My Sales Today").</summary>
    public static bool IsUserScoped(this WidgetComponents widget) =>
        widget == WidgetComponents.MySalesTodayStatWidget;

    /// <summary>CSS grid column class used by the dashboard widget grid (12 column grid).</summary>
    public static string GetColumnClass(this WidgetComponents widget) => widget switch
    {
        WidgetComponents.QuickActionsWidget => "widget-col-4",
        WidgetComponents.TopProductsWidget => "widget-col-4",
        WidgetComponents.RevenueLast7ChartWidget => "widget-col-8",
        WidgetComponents.RecentOrdersWidget => "widget-col-8",
        WidgetComponents.LowStockListWidget => "widget-col-12",
        _ => "widget-col-3"
    };

    /// <summary>Default widgets assigned to a new user or restored by "Reset to Role Defaults".</summary>
    public static IList<(WidgetComponents Component, WidgetType Type)> GetRoleDefaults(string? roleName)
    {
        string role = (roleName ?? string.Empty).Trim().ToLowerInvariant();
        return role switch
        {
            "admin" => new List<(WidgetComponents, WidgetType)>
            {
                (WidgetComponents.TodayRevenueStatWidget, WidgetType.Essentials),
                (WidgetComponents.TotalRevenueStatWidget, WidgetType.Essentials),
                (WidgetComponents.ActiveOrdersStatWidget, WidgetType.Essentials),
                (WidgetComponents.TodayOrdersStatWidget, WidgetType.Essentials),
                (WidgetComponents.QuickActionsWidget, WidgetType.Essentials),
                (WidgetComponents.RevenueLast7ChartWidget, WidgetType.Essentials),
                (WidgetComponents.TopProductsWidget, WidgetType.Essentials),
                (WidgetComponents.RecentOrdersWidget, WidgetType.Essentials),
                (WidgetComponents.LowStockStatWidget, WidgetType.Alert),
                (WidgetComponents.CatalogStatWidget, WidgetType.Essentials),
                (WidgetComponents.CustomersStatWidget, WidgetType.Essentials),
                (WidgetComponents.OnlineOrdersStatWidget, WidgetType.Essentials),
                (WidgetComponents.LowStockListWidget, WidgetType.Alert)
            },
            "manager" => new List<(WidgetComponents, WidgetType)>
            {
                (WidgetComponents.TodayRevenueStatWidget, WidgetType.Essentials),
                (WidgetComponents.TotalRevenueStatWidget, WidgetType.Essentials),
                (WidgetComponents.ActiveOrdersStatWidget, WidgetType.Essentials),
                (WidgetComponents.TodayOrdersStatWidget, WidgetType.Essentials),
                (WidgetComponents.QuickActionsWidget, WidgetType.Essentials),
                (WidgetComponents.RevenueLast7ChartWidget, WidgetType.Essentials),
                (WidgetComponents.TopProductsWidget, WidgetType.Essentials),
                (WidgetComponents.RecentOrdersWidget, WidgetType.Essentials),
                (WidgetComponents.LowStockStatWidget, WidgetType.Alert),
                (WidgetComponents.CatalogStatWidget, WidgetType.Essentials),
                (WidgetComponents.CustomersStatWidget, WidgetType.Essentials),
                (WidgetComponents.OnlineOrdersStatWidget, WidgetType.Essentials),
                (WidgetComponents.LowStockListWidget, WidgetType.Alert)
            },
            "cashier" => new List<(WidgetComponents, WidgetType)>
            {
                (WidgetComponents.TodayRevenueStatWidget, WidgetType.Essentials),
                (WidgetComponents.TodayOrdersStatWidget, WidgetType.Essentials),
                (WidgetComponents.ActiveOrdersStatWidget, WidgetType.Essentials),
                (WidgetComponents.MySalesTodayStatWidget, WidgetType.Essentials),
                (WidgetComponents.QuickActionsWidget, WidgetType.Essentials),
                (WidgetComponents.RecentOrdersWidget, WidgetType.Essentials)
            },
            _ => new List<(WidgetComponents, WidgetType)>()
        };
    }
}
