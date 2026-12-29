using ClothShowroom.Domain.Widgets;

namespace ClothShowroom.Web.Components.Widgets;

/// <summary>
/// Blazor equivalent of the Razor Pages ViewComponent convention used in the
/// Diagnostic Management System: each <see cref="WidgetComponents"/> member
/// name is resolved to the component class with the same name in this
/// namespace (e.g. TodayRevenueStatWidget.razor).
/// </summary>
public static class WidgetRegistry
{
    private const string WidgetNamespace = "ClothShowroom.Web.Components.Widgets";

    private static readonly Dictionary<WidgetComponents, Type?> Map = Build();

    private static Dictionary<WidgetComponents, Type?> Build()
    {
        var types = typeof(WidgetRegistry).Assembly.GetTypes()
            .Where(t => t.Namespace == WidgetNamespace && t.IsClass && !t.IsAbstract)
            .GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var map = new Dictionary<WidgetComponents, Type?>();
        foreach (var value in Enum.GetValues<WidgetComponents>())
            map[value] = types.TryGetValue(value.ToString(), out var type) ? type : null;
        return map;
    }

    /// <summary>Returns the Razor component type for a widget, or null when it is missing.</summary>
    public static Type? Resolve(WidgetComponents component) =>
        Map.TryGetValue(component, out var type) ? type : null;

    public static bool IsRegistered(WidgetComponents component) => Resolve(component) is not null;
}
