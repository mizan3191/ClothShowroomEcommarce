using Microsoft.EntityFrameworkCore;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;

namespace ClothShowroom.DataAccess.Interfaces;

public interface IUserManager
{
    Task<AppUser?> AuthenticateAsync(string username, string password);
}

public interface IProductManager
{
    Task<List<Product>> GetAllAsync();
    Task<Product?> GetAsync(int id);
    Task<(Product? Item, string? Error)> CreateAsync(Product product);
}

public interface ICustomerManager
{
    Task<Customer?> GetAsync(int id);
    Task<(Customer? Item, string? Error)> CreateAsync(Customer customer);
    Task<List<Customer>> GetAllAsync();
}

public interface IOrderManager
{
    Task<(Order? Order, string? Error)> CreateAsync(int customerId, List<(int VariantId, int Quantity)> lines, string collectedBy);
    Task<List<Order>> GetAllAsync();
    Task<Order?> GetAsync(int id);
    Task<(bool Ok, string? Error)> CollectPaymentAsync(int orderId, decimal amount, PaymentMethod method, string collectedBy, string note);
    Task<(bool Ok, string? Error)> UpdateStatusAsync(int orderId, OrderStatus status);
}
