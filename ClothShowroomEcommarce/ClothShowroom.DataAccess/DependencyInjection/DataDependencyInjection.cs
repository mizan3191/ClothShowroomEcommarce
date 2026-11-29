using Microsoft.Extensions.DependencyInjection;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.DataAccess.Managers;

namespace ClothShowroom.DataAccess.DependencyInjection;

public static class DataDependencyInjection
{
    public static IServiceCollection AddDataAccessManagers(this IServiceCollection services)
    {
        services.AddScoped<IUserManager, UserManager>();
        services.AddScoped<IProductManager, ProductManager>();
        services.AddScoped<ICustomerManager, CustomerManager>();
        services.AddScoped<IOrderManager, OrderManager>();
        return services;
    }
}
