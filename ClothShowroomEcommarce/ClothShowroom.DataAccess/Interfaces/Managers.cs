using ClothShowroom.Common;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;
using ClothShowroom.Domain.Widgets;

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

public interface IImageManager
{
    Task<StoredImage?> GetAsync(int id);
    Task<(StoredImage? Image, string? Error)> SaveAsync(string fileName, string contentType, byte[] data);
    Task DeleteIfUnusedAsync(int id);
}

public interface ICategoryManager
{
    Task<List<Category>> GetAllAsync(bool activeOnly = false);
    Task<Category?> GetAsync(int id);
    Task<(Category? Item, string? Error)> CreateAsync(Category category, ImageUploadRequest? uploadedImage = null);
    Task<(bool Ok, string? Error)> UpdateAsync(Category category, ImageUploadRequest? uploadedImage = null, bool clearUploadedImage = false);
    Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active);
}

public interface IProductManager
{
    Task<List<Product>> GetStorefrontAsync(string? categorySlug = null, string? search = null, string? sort = null);
    Task<ProductSearchResponse> SearchStorefrontAsync(string? search, string? categorySlug = null, string? sort = null, int take = 0);
    Task<List<Product>> GetFeaturedAsync(int take = 8);
    Task<List<Product>> GetAllAsync();
    Task<List<ProductStockRow>> GetStockReportAsync();
    Task<Product?> GetAsync(int id);
    Task<Product?> GetBySlugAsync(string slug);
    Task<(Product? Item, string? Error)> CreateAsync(Product product, IEnumerable<ProductVariant> variants, IEnumerable<ImageUploadRequest>? images = null);
    Task<(bool Ok, string? Error)> UpdateAsync(Product product);
    Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active);
    Task<(bool Ok, string? Error)> UpsertVariantAsync(ProductVariant variant);
    Task<(bool Ok, string? Error)> DeleteVariantAsync(int variantId);
    Task<(List<ProductImage> Added, string? Error)> AddImagesAsync(int productId, IEnumerable<ImageUploadRequest> images);
    Task<(bool Ok, string? Error)> SetPrimaryImageAsync(int productId, int productImageId);
    Task<(bool Ok, string? Error)> DeleteImageAsync(int productId, int productImageId);
}

public interface ICustomerManager
{
    Task<Customer?> GetAsync(int id);
    Task<Customer?> FindByPhoneAsync(string phone);
    Task<List<Customer>> GetAllAsync(string? search = null);
    Task<(Customer? Item, string? Error)> CreateAsync(Customer customer);
    Task<(bool Ok, string? Error)> UpdateAsync(Customer customer);
}

public interface ICustomerAccountManager
{
    Task<(Customer? Customer, string? Error)> RegisterAsync(string fullName, string username, string password, string phone, string email);
    Task<Customer?> AuthenticateAsync(string username, string password);
    Task<Customer?> GetCustomerAsync(int customerId);
}

public interface IOrderManager
{
    Task<(Order? Order, string? Error)> PlaceAsync(PlaceOrderRequest request);
    Task<List<Order>> GetAllAsync(OrderChannel? channel = null, OrderStatus? status = null, string? search = null, DateTime? fromUtc = null, DateTime? toUtcExclusive = null);
    Task<List<Order>> GetForCustomerAsync(int customerId);
    Task<List<Order>> GetForTrackingAsync(string term);
    Task<Order?> GetAsync(int id);
    Task<(bool Ok, string? Error)> CollectPaymentAsync(int orderId, decimal amount, PaymentMethod method, string collectedBy, string reference, string note);
    Task<(bool Ok, string? Error)> SetGatewayPaymentIdAsync(int orderId, string gatewayPaymentId, string? payerReference = null);
    Task<Order?> GetByGatewayPaymentIdAsync(string gatewayPaymentId);
    Task<(bool Ok, string? Error)> ConfirmGatewayPaymentAsync(int orderId, PaymentMethod method, string transactionId, string gatewayName, string payerAccount = "");
    Task<(bool Ok, string? Error)> UpdateStatusAsync(int orderId, OrderStatus status);
}

public interface IDashboardManager
{
    Task<DashboardSummary> GetSummaryAsync(string? username = null);
}

/// <summary>Per-user dashboard widget assignments (add, remove, reorder, reset to role defaults).</summary>
public interface IWidgetManager
{
    Task<List<Widget>> GetUserWidgetsAsync(int userId);
    Task<bool> IsAssignedAsync(int userId, WidgetComponents component);
    Task<(Widget? Widget, string? Error)> AssignAsync(Widget widget);
    Task<bool> RemoveAsync(int id);
    Task<bool> MoveAsync(int id, int userId, string direction);
    Task ResetUserWidgetsAsync(int userId, string roleName);
}

public interface IAnalyticsManager
{
    Task<CustomerInsights> GetInsightsAsync();
}

/// <summary>
/// Read-only analytics tools exposed to the admin AI assistant. Each method returns
/// aggregates only and must never expose customer PII (see docs/AI-Database-Access-Policy.md).
/// </summary>
public interface IAiAnalyticsManager
{
    Task<string?> FindCatalogMatchAsync(string question);
    Task<AiToolResult> GetSalesSummaryAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel);
    Task<AiToolResult> GetTopProductsAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel, int take = 5, string? search = null);
    Task<AiToolResult> GetProductSalesAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel, string search, string? question = null);
    Task<AiToolResult> GetStockOverviewAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel, int take = 20, string? search = null, string? question = null);
    Task<AiToolResult> GetPaymentMixAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel);
    Task<AiToolResult> GetOrderTrendAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel);
    Task<AiToolResult> GetOrderStatusSummaryAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel);
    Task<AiToolResult> GetCustomerSummaryAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel);
    Task<AiToolResult> GetSearchTrendsAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel, int take = 10);
    Task<AiToolResult> GetCancellationsAsync(DateTime fromUtc, DateTime toUtcExclusive, string rangeLabel);
}

public interface ISupplierManager
{
    Task<List<Supplier>> GetAllAsync(bool activeOnly = false, string? search = null);
    Task<List<SupplierSummaryDto>> GetSummariesAsync(string? search = null);
    Task<Supplier?> GetAsync(int id);
    Task<(Supplier? Item, string? Error)> CreateAsync(Supplier supplier);
    Task<(bool Ok, string? Error)> UpdateAsync(Supplier supplier);
    Task<(bool Ok, string? Error)> SetActiveAsync(int id, bool active);
}

public interface IPurchaseManager
{
    Task<(Purchase? Purchase, string? Error)> CreateAsync(CreatePurchaseRequest request);
    Task<List<Purchase>> GetAllAsync(int? supplierId = null, string? search = null);
    Task<Purchase?> GetAsync(int id);
    Task<(bool Ok, string? Error)> RecordPaymentAsync(int purchaseId, decimal amount, PaymentMethod method, string paidBy, string reference, string note);
    Task<List<StockMovement>> GetStockMovementsAsync(int? productId = null, int? variantId = null, StockMovementType? type = null, string? search = null, int take = 250);
}

public interface IAuditLogManager
{
    Task<List<AuditLog>> GetRecentAsync(int take = 300);
    Task DeleteAsync(int id);
    Task ClearAsync();
}

public interface IErrorLogManager
{
    Task<List<ErrorLog>> GetRecentAsync(int take = 300);
    Task LogAsync(ErrorLog log);
    Task DeleteAsync(int id);
    Task ClearAsync();
}

/// <summary>
/// Single-row storefront content: footer "Visit Us" block and the home page
/// showroom section (text + image). Managed from Admin → Showroom Info.
/// </summary>
public interface IShowroomProfileManager
{
    Task<ShowroomProfile> GetAsync();
    Task<(bool Ok, string? Error)> SaveAsync(
        ShowroomProfile profile,
        ImageUploadRequest? uploadedImage = null,
        bool removeImage = false,
        string? updatedBy = null);
}
