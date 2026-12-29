using Microsoft.Extensions.DependencyInjection;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.DataAccess.Managers;
using ClothShowroom.DataAccess.Search;

namespace ClothShowroom.DataAccess.DependencyInjection;

public static class DataDependencyInjection
{
    public static IServiceCollection AddDataAccessManagers(this IServiceCollection services)
    {
        services.AddSingleton<ProductCatalogCache>();
        services.AddScoped<IUserManager, UserManager>();
        services.AddScoped<IImageManager, ImageManager>();
        services.AddScoped<ICategoryManager, CategoryManager>();
        services.AddScoped<IProductManager, ProductManager>();
        services.AddScoped<ICustomerManager, CustomerManager>();
        services.AddScoped<ICustomerAccountManager, CustomerAccountManager>();
        services.AddScoped<IOrderManager, OrderManager>();
        services.AddScoped<IDashboardManager, DashboardManager>();
        services.AddScoped<IWidgetManager, WidgetManager>();
        services.AddScoped<IAnalyticsManager, AnalyticsManager>();
        services.AddScoped<IAiAnalyticsManager, AiAnalyticsManager>();
        services.AddScoped<ISupplierManager, SupplierManager>();
        services.AddScoped<IPurchaseManager, PurchaseManager>();
        services.AddScoped<IAuditLogManager, AuditLogManager>();
        services.AddScoped<IErrorLogManager, ErrorLogManager>();
        services.AddScoped<IShowroomProfileManager, ShowroomProfileManager>();
        services.AddSingleton<INotificationManager, NotificationManager>();
        return services;
    }
}
