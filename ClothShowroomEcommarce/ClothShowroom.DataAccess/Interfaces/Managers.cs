using ClothShowroom.Common;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;

namespace ClothShowroom.DataAccess.Interfaces;

public interface IUserManager
{
    Task<AppUser?> AuthenticateAsync(string username, string password);
    Task<List<AppUser>> GetAllAsync();
    Task<AppUser?> GetAsync(int id);
    Task<(AppUser? User, string? Error)> CreateAsync(AppUser user, string password);
    Task<(bool Ok, string? Error)> UpdateAsync(AppUser user);
    Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active);
    Task<(bool Ok, string? Error)> ResetPasswordAsync(int id, string newPassword);
}

public interface ICategoryManager
{
    Task<List<Category>> GetAllAsync(bool activeOnly = false);
    Task<Category?> GetAsync(int id);
    Task<(Category? Item, string? Error)> CreateAsync(Category category);
    Task<(bool Ok, string? Error)> UpdateAsync(Category category);
    Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active);
}

public interface IProductManager
{
    Task<List<Product>> GetStorefrontAsync(string? categorySlug = null, string? search = null, string? sort = null);
    Task<List<Product>> GetFeaturedAsync(int take = 8);
    Task<List<Product>> GetAllAsync();
    Task<Product?> GetAsync(int id);
    Task<Product?> GetBySlugAsync(string slug);
    Task<(Product? Item, string? Error)> CreateAsync(Product product, IEnumerable<ProductVariant> variants);
    Task<(bool Ok, string? Error)> UpdateAsync(Product product);
    Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active);
    Task<(bool Ok, string? Error)> UpsertVariantAsync(ProductVariant variant);
    Task<(bool Ok, string? Error)> DeleteVariantAsync(int variantId);
}

public interface ICustomerManager
{
    Task<Customer?> GetAsync(int id);
    Task<Customer?> FindByPhoneAsync(string phone);
    Task<List<Customer>> GetAllAsync(string? search = null);
    Task<(Customer? Item, string? Error)> CreateAsync(Customer customer);
    Task<(bool Ok, string? Error)> UpdateAsync(Customer customer);
}

public interface IOrderManager
{
    Task<(Order? Order, string? Error)> PlaceAsync(PlaceOrderRequest request);
    Task<List<Order>> GetAllAsync(OrderChannel? channel = null, OrderStatus? status = null, string? search = null);
    Task<Order?> GetAsync(int id);
    Task<(bool Ok, string? Error)> CollectPaymentAsync(int orderId, decimal amount, PaymentMethod method, string collectedBy, string reference, string note);
    Task<(bool Ok, string? Error)> UpdateStatusAsync(int orderId, OrderStatus status);
}

public interface IDashboardManager
{
    Task<DashboardSummary> GetSummaryAsync();
}
