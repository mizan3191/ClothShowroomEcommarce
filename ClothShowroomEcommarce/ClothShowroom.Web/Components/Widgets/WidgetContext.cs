using ClothShowroom.Common;
using ClothShowroom.Domain.Security;

namespace ClothShowroom.Web.Components.Widgets;

/// <summary>
/// Everything a dashboard widget needs for one render: the shared dashboard
/// snapshot plus the signed-in staff member's identity and page permissions.
/// Passed as a single DynamicComponent parameter to every widget.
/// </summary>
public sealed class WidgetContext
{
    public DashboardSummary Summary { get; init; } = new();
    public int UserId { get; init; }
    public string Username { get; init; } = "";
    public string Role { get; init; } = "";
    public HashSet<string> AllowedPages { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public bool Can(string pageKey) =>
        string.Equals(Role, "Admin", StringComparison.OrdinalIgnoreCase)
        || AllowedPages.Contains(StaffPages.All)
        || AllowedPages.Contains(pageKey);
}
