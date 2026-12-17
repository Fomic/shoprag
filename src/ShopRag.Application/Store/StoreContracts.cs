using ShopRag.Domain.Entities;

namespace ShopRag.Application.Store;

public sealed record ProductQuery(int Page = 1, int PageSize = 20, Guid? CategoryId = null, decimal? MinPrice = null,
    decimal? MaxPrice = null, Guid? ProductTypeId = null, string? Brand = null, double? MinRating = null,
    bool FeaturedOnly = false, bool InStock = false, string? Sort = null, IReadOnlyDictionary<string, string[]>? Attributes = null,
    bool DiscountedOnly = false, string? Search = null);
public sealed record ProductAttributeInput(string Name, string Value);
public sealed record ProductInput(string Name, string Description, decimal Price, Guid CategoryId, string Sku, int StockQuantity, Guid? ProductTypeId = null, string? Brand = null, string? ImageUrl = null, IReadOnlyList<ProductAttributeInput>? Attributes = null, decimal? OriginalPrice = null, bool IsFeatured = false);
public sealed record ProductDto(Guid Id, string Name, string Description, decimal Price, Guid CategoryId, string Sku, int StockQuantity, DateTimeOffset CreatedAt, Guid? ProductTypeId, string? ProductTypeName, string? Brand, string? ImageUrl, decimal? OriginalPrice = null, bool IsFeatured = false, double AverageRating = 0, int ReviewCount = 0,
    DateTimeOffset? DiscountStartsAt = null, DateTimeOffset? DiscountEndsAt = null, decimal? DiscountPercent = null, decimal? DiscountBasePrice = null);
public sealed record ProductPage(IReadOnlyList<ProductDto> Items, int Page, int PageSize, int TotalCount);
public sealed record CatalogAttributeFacet(string Name, IReadOnlyList<string> Values);
public sealed record CatalogFacets(decimal? MaxPrice, IReadOnlyList<CatalogAttributeFacet> Attributes);
public sealed record CartItemInput(Guid ProductId, int Quantity);
public sealed record CartItemDto(Guid Id, Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal,
    int StockQuantity, decimal? PreviousUnitPrice = null);
public sealed record CartDto(Guid Id, Guid CustomerId, IReadOnlyList<CartItemDto> Items, decimal Total);
public sealed record CheckoutDetails(string RecipientName, string Email, string Phone, string ShippingAddress,
    string? NovaPoshtaCityRef = null, string? NovaPoshtaCityName = null,
    string? NovaPoshtaWarehouseRef = null, string? NovaPoshtaWarehouseName = null, string? QuoteToken = null);
public sealed record CheckoutLine(Guid ProductId, int Quantity, decimal UnitPrice);
public sealed record CheckoutAcceptance(IReadOnlyList<CheckoutLine> Lines, decimal? DeliveryCost, decimal CashOnDeliveryFee);
public sealed record OrderDto(Guid Id, Guid CustomerId, DateTimeOffset CreatedAt, string Status, string RecipientName, string Email, string Phone, string ShippingAddress, IReadOnlyList<OrderItemDto> Items, decimal Total, IReadOnlyList<OrderStatusHistoryDto> StatusHistory, bool CanBeCancelled, string? CarrierName, string? TrackingNumber, string? TrackingUrl,
    string? NovaPoshtaCityRef = null, string? NovaPoshtaCityName = null,
    string? NovaPoshtaWarehouseRef = null, string? NovaPoshtaWarehouseName = null,
    string? PaymentMethod = null, decimal? DeliveryCost = null, decimal? CashOnDeliveryFee = null, string? GuestAccessToken = null);
public sealed record OrderStatusHistoryDto(string Status, DateTimeOffset ChangedAt);
public sealed record OrderPage(IReadOnlyList<OrderDto> Items, int Page, int PageSize, int TotalCount);
public sealed record OrderItemDto(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);
public sealed record ProductRatingSummary(Guid ProductId, double AverageRating, int ReviewCount);

public interface IStoreService
{
    Task<ProductPage> GetProductsAsync(ProductQuery query, CancellationToken cancellationToken);
    Task<CatalogFacets> GetCatalogFacetsAsync(ProductQuery query, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProductRatingSummary>> GetRatingSummariesAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken);
    Task<ProductDto> GetProductAsync(Guid id, CancellationToken cancellationToken);
    Task<ProductDto> CreateProductAsync(ProductInput input, CancellationToken cancellationToken);
    Task<ProductDto> UpdateProductAsync(Guid id, ProductInput input, CancellationToken cancellationToken);
    Task<ProductDto> SetProductDiscountAsync(Guid id, decimal? percent, CancellationToken cancellationToken, DateTimeOffset? startsAt = null, DateTimeOffset? endsAt = null);
    Task DeleteProductAsync(Guid id, CancellationToken cancellationToken);
    Task<CartDto> GetCartAsync(Guid customerId, CancellationToken cancellationToken);
    Task<CartDto> AddCartItemAsync(Guid customerId, CartItemInput input, CancellationToken cancellationToken);
    Task<CartDto> UpdateCartItemAsync(Guid customerId, Guid itemId, int quantity, CancellationToken cancellationToken);
    Task<CartDto> RemoveCartItemAsync(Guid customerId, Guid itemId, CancellationToken cancellationToken);
    Task<CartDto> MergeCartAsync(Guid sourceCustomerId, Guid targetCustomerId, CancellationToken cancellationToken);
    Task<OrderDto> CreateOrderAsync(Guid customerId, CheckoutDetails details, CancellationToken cancellationToken,
        CheckoutAcceptance? acceptance = null, bool isGuest = false);
    Task<OrderDto> GetOrderAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken);
    Task<OrderDto> CancelCustomerOrderAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken);
    Task<OrderPage> GetCustomerOrdersAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken);
    Task<OrderPage> GetAdminOrdersAsync(int page, int pageSize, CancellationToken cancellationToken);
    Task<OrderDto> UpdateOrderStatusAsync(Guid orderId, OrderStatus status, CancellationToken cancellationToken);
    Task<OrderDto> UpdateOrderTrackingAsync(Guid orderId, string carrierName, string trackingNumber, string? trackingUrl, CancellationToken cancellationToken);
}

public interface IStoreRepository
{
    Task<(IReadOnlyList<Product> Products, int TotalCount)> GetProductsAsync(ProductQuery query, CancellationToken cancellationToken);
    Task<CatalogFacets> GetCatalogFacetsAsync(ProductQuery query, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProductRatingSummary>> GetRatingSummariesAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken);
    Task<Product?> GetProductAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> CategoryExistsAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> ProductTypeBelongsToCategoryAsync(Guid typeId, Guid categoryId, CancellationToken cancellationToken);
    Task<Guid> GetOrCreateDefaultProductTypeIdAsync(Guid categoryId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProductTypeAttributeDefinition>> GetProductTypeAttributesAsync(Guid typeId, CancellationToken cancellationToken);
    Task<bool> SkuExistsAsync(string sku, Guid? exceptProductId, CancellationToken cancellationToken);
    void AddProduct(Product product);
    void AddProductAttributes(IReadOnlyList<ProductAttribute> attributes);
    void RemoveProduct(Product product);
    Task<bool> CustomerExistsAsync(Guid id, CancellationToken cancellationToken);
    Task<Cart?> GetCartAsync(Guid customerId, CancellationToken cancellationToken);
    void AddCart(Cart cart);
    void AddOrder(Order order);
    void AddOrderConfirmation(OrderConfirmationNotification notification);
    Task QueueOrderTrackingAsync(Order order, CancellationToken cancellationToken);
    void AddOrderStatusHistory(OrderStatusHistory history);
    Task<Order?> GetOrderAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken);
    Task<(IReadOnlyList<Order> Orders, int TotalCount)> GetCustomerOrdersAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken);
    Task<(IReadOnlyList<Order> Orders, int TotalCount)> GetAdminOrdersAsync(int page, int pageSize, CancellationToken cancellationToken);
    Task<Order?> GetOrderForUpdateAsync(Guid orderId, CancellationToken cancellationToken);
    Task<Order?> GetCustomerOrderForUpdateAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken);
}

public sealed class StoreNotFoundException(string message) : Exception(message);
public sealed class StoreConflictException(string message) : Exception(message);
