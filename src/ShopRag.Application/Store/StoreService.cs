using ShopRag.Domain.Entities;

namespace ShopRag.Application.Store;

public sealed class StoreService(IStoreRepository repository) : IStoreService
{
    public async Task<ProductPage> GetProductsAsync(ProductQuery query, CancellationToken cancellationToken)
    {
        ValidateQuery(query);
        var result = await repository.GetProductsAsync(query, cancellationToken);
        var ratings = (await repository.GetRatingSummariesAsync(result.Products.Select(product => product.Id).ToArray(), cancellationToken))
            .ToDictionary(summary => summary.ProductId);
        return new ProductPage(result.Products.Select(product => ToDto(product, ratings.GetValueOrDefault(product.Id))).ToArray(), query.Page, query.PageSize, result.TotalCount);
    }

    public Task<CatalogFacets> GetCatalogFacetsAsync(ProductQuery query, CancellationToken cancellationToken)
    {
        ValidateQuery(query);
        return repository.GetCatalogFacetsAsync(query, cancellationToken);
    }

    public async Task<IReadOnlyList<ProductRatingSummary>> GetRatingSummariesAsync(IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken) =>
        await repository.GetRatingSummariesAsync(productIds, cancellationToken);

    public async Task<ProductDto> GetProductAsync(Guid id, CancellationToken cancellationToken) =>
        ToDto(await FindProductAsync(id, cancellationToken));

    public async Task<ProductDto> CreateProductAsync(ProductInput input, CancellationToken cancellationToken)
    {
        input = await EnsureProductTypeAsync(input, cancellationToken);
        await ValidateProductAsync(input, null, cancellationToken);
        var product = new Product(input.Name, input.Description, input.Price, input.CategoryId, input.Sku, input.StockQuantity, productTypeId: input.ProductTypeId, brand: input.Brand, imageUrl: input.ImageUrl, originalPrice: input.OriginalPrice, isFeatured: input.IsFeatured);
        product.ReplaceAttributes((input.Attributes ?? []).Select(attribute => (attribute.Name, attribute.Value)));
        repository.AddProduct(product);
        await repository.SaveChangesAsync(cancellationToken);
        return ToDto(product);
    }

    public async Task<ProductDto> UpdateProductAsync(Guid id, ProductInput input, CancellationToken cancellationToken)
    {
        var product = await FindProductAsync(id, cancellationToken);
        input = await EnsureProductTypeAsync(input, cancellationToken);
        await ValidateProductAsync(input, id, cancellationToken);
        product.UpdateDetails(input.Name, input.Description, input.Price, input.CategoryId, input.Sku, input.StockQuantity, input.ProductTypeId, input.Brand, input.ImageUrl, input.OriginalPrice, input.IsFeatured);
        var newAttributes = product.ReplaceAttributes((input.Attributes ?? []).Select(attribute => (attribute.Name, attribute.Value)));
        repository.AddProductAttributes(newAttributes);
        await repository.SaveChangesAsync(cancellationToken);
        return ToDto(product);
    }

    public Task<ProductDto> SetProductDiscountAsync(Guid id, decimal? percent, CancellationToken cancellationToken, DateTimeOffset? startsAt = null, DateTimeOffset? endsAt = null) =>
        repository.ExecuteInTransactionAsync(async token =>
        {
            var product = await FindProductAsync(id, token);
            product.SetDiscount(percent, startsAt, endsAt);
            return ToDto(product);
        }, cancellationToken);

    public async Task DeleteProductAsync(Guid id, CancellationToken cancellationToken)
    {
        repository.RemoveProduct(await FindProductAsync(id, cancellationToken));
        await repository.SaveChangesAsync(cancellationToken);
    }

    public async Task<CartDto> GetCartAsync(Guid customerId, CancellationToken cancellationToken) =>
        ToDto(await GetOrCreateCartAsync(customerId, cancellationToken));

    public Task<CartDto> AddCartItemAsync(Guid customerId, CartItemInput input, CancellationToken cancellationToken) =>
        repository.ExecuteInTransactionAsync(async token =>
        {
            var cart = await GetOrCreateCartAsync(customerId, token);
            var product = await FindProductAsync(input.ProductId, token);
            var alreadyInCart = cart.Items.FirstOrDefault(item => item.ProductId == product.Id)?.Quantity ?? 0;
            if ((long)alreadyInCart + input.Quantity > product.StockQuantity)
                throw new StoreConflictException("Requested quantity exceeds available stock.");
            cart.AddItem(product, input.Quantity);
            return ToDto(cart);
        }, cancellationToken);

    public Task<CartDto> UpdateCartItemAsync(Guid customerId, Guid itemId, int quantity, CancellationToken cancellationToken) =>
        repository.ExecuteInTransactionAsync(async token =>
        {
            var cart = await repository.GetCartAsync(customerId, token);
            var item = cart?.Items.FirstOrDefault(candidate => candidate.Id == itemId);
            if (cart is null || item is null) throw new StoreNotFoundException("Cart item was not found.");
            var product = await FindProductAsync(item.ProductId, token);
            if (quantity > product.StockQuantity) throw new StoreConflictException("Requested quantity exceeds available stock.");
            cart.SetItemQuantity(itemId, product, quantity);
            return ToDto(cart);
        }, cancellationToken);

    public async Task<CartDto> RemoveCartItemAsync(Guid customerId, Guid itemId, CancellationToken cancellationToken)
    {
        var cart = await GetOrCreateCartAsync(customerId, cancellationToken);
        if (!cart.RemoveItem(itemId)) throw new StoreNotFoundException("Cart item was not found.");
        await repository.SaveChangesAsync(cancellationToken);
        return ToDto(cart);
    }

    public Task<CartDto> MergeCartAsync(Guid sourceCustomerId, Guid targetCustomerId, CancellationToken cancellationToken) =>
        repository.ExecuteInTransactionAsync(async token =>
        {
            if (sourceCustomerId == Guid.Empty || targetCustomerId == Guid.Empty)
                throw new ArgumentException("Both customer IDs are required.");
            if (sourceCustomerId == targetCustomerId)
                return ToDto(await repository.GetCartAsync(targetCustomerId, token)
                    ?? throw new StoreNotFoundException("Target cart was not found."));

            var sourceCart = await repository.GetCartAsync(sourceCustomerId, token);
            var targetCart = await repository.GetCartAsync(targetCustomerId, token);
            if (targetCart is null)
            {
                if (!await repository.CustomerExistsAsync(targetCustomerId, token))
                    throw new StoreNotFoundException("Target customer was not found.");
                targetCart = new Cart(targetCustomerId);
                repository.AddCart(targetCart);
            }

            if (sourceCart is null) return ToDto(targetCart);
            foreach (var sourceItem in sourceCart.Items)
            {
                var product = await FindProductAsync(sourceItem.ProductId, token);
                var targetQuantity = targetCart.Items.FirstOrDefault(item => item.ProductId == product.Id)?.Quantity ?? 0;
                if ((long)targetQuantity + sourceItem.Quantity > product.StockQuantity)
                    throw new StoreConflictException($"Not enough stock to merge '{product.Name}' into the account cart.");
                targetCart.AddItem(product, sourceItem.Quantity);
            }

            sourceCart.Clear();
            return ToDto(targetCart);
        }, cancellationToken);

    public Task<OrderDto> CreateOrderAsync(Guid customerId, CheckoutDetails details, CancellationToken cancellationToken,
        CheckoutAcceptance? acceptance = null, bool isGuest = false) =>
        repository.ExecuteInTransactionAsync(async token =>
        {
            var cart = await repository.GetCartAsync(customerId, token)
                ?? throw new StoreNotFoundException("Cart was not found.");
            if (cart.Items.Count == 0) throw new StoreConflictException("Cannot create an order from an empty cart.");
            var pricingAt = DateTimeOffset.UtcNow;
            if (acceptance is not null && !ToDto(cart, pricingAt).Items
                    .Select(item => new CheckoutLine(item.ProductId, item.Quantity, item.UnitPrice)).OrderBy(item => item.ProductId)
                    .SequenceEqual(acceptance.Lines.OrderBy(item => item.ProductId)))
                throw new StoreConflictException("Cart changed. Review the refreshed checkout before placing the order.");

            var order = new Order(customerId, details.RecipientName, details.Email, details.Phone, details.ShippingAddress,
                details.NovaPoshtaCityRef, details.NovaPoshtaCityName, details.NovaPoshtaWarehouseRef, details.NovaPoshtaWarehouseName);
            if (acceptance is not null) order.SetCashOnDelivery(acceptance.DeliveryCost, acceptance.CashOnDeliveryFee);
            foreach (var cartItem in cart.Items)
            {
                var product = await FindProductAsync(cartItem.ProductId, token);
                try
                {
                    product.DecreaseStock(cartItem.Quantity);
                }
                catch (InvalidOperationException exception)
                {
                    throw new StoreConflictException(exception.Message);
                }
                order.AddItem(product, cartItem.Quantity, pricingAt);
            }

            cart.Clear();
            repository.AddOrder(order);
            repository.AddOrderConfirmation(new OrderConfirmationNotification(order.Id, isGuest, order.CreatedAt));
            return ToDto(order);
        }, cancellationToken);

    public async Task<OrderDto> GetOrderAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken)
    {
        var order = await repository.GetOrderAsync(customerId, orderId, cancellationToken)
            ?? throw new StoreNotFoundException("Order was not found.");
        return ToDto(order);
    }

    public async Task<OrderPage> GetCustomerOrdersAsync(Guid customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("Customer ID is required.", nameof(customerId));
        if (page < 1) throw new ArgumentException("Page must be at least 1.", nameof(page));
        if (pageSize is < 1 or > 100) throw new ArgumentException("Page size must be between 1 and 100.", nameof(pageSize));
        var result = await repository.GetCustomerOrdersAsync(customerId, page, pageSize, cancellationToken);
        return new OrderPage(result.Orders.Select(ToDto).ToArray(), page, pageSize, result.TotalCount);
    }

    public async Task<OrderPage> GetAdminOrdersAsync(int page, int pageSize, CancellationToken cancellationToken)
    {
        if (page < 1) throw new ArgumentException("Page must be at least 1.", nameof(page));
        if (pageSize is < 1 or > 100) throw new ArgumentException("Page size must be between 1 and 100.", nameof(pageSize));
        var result = await repository.GetAdminOrdersAsync(page, pageSize, cancellationToken);
        return new OrderPage(result.Orders.Select(ToDto).ToArray(), page, pageSize, result.TotalCount);
    }

    public Task<OrderDto> UpdateOrderStatusAsync(Guid orderId, OrderStatus status, CancellationToken cancellationToken) =>
        repository.ExecuteInTransactionAsync(async token =>
        {
            var order = await repository.GetOrderForUpdateAsync(orderId, token)
                ?? throw new StoreNotFoundException("Order was not found.");
            return await ApplyOrderStatusAsync(order, status, token);
        }, cancellationToken);

    public Task<OrderDto> UpdateOrderTrackingAsync(Guid orderId, string carrierName, string trackingNumber, string? trackingUrl, CancellationToken cancellationToken) =>
        repository.ExecuteInTransactionAsync(async token =>
        {
            var order = await repository.GetOrderForUpdateAsync(orderId, token)
                ?? throw new StoreNotFoundException("Order was not found.");
            try
            {
                order.SetTrackingDetails(carrierName, trackingNumber, trackingUrl);
            }
            catch (InvalidOperationException exception)
            {
                throw new StoreConflictException(exception.Message);
            }
            await repository.QueueOrderTrackingAsync(order, token);
            return ToDto(order);
        }, cancellationToken);

    public Task<OrderDto> CancelCustomerOrderAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken) =>
        repository.ExecuteInTransactionAsync(async token =>
        {
            if (customerId == Guid.Empty) throw new ArgumentException("Customer ID is required.", nameof(customerId));
            var order = await repository.GetCustomerOrderForUpdateAsync(customerId, orderId, token)
                ?? throw new StoreNotFoundException("Order was not found.");
            return await ApplyOrderStatusAsync(order, OrderStatus.Cancelled, token);
        }, cancellationToken);

    private async Task<OrderDto> ApplyOrderStatusAsync(Order order, OrderStatus status, CancellationToken cancellationToken)
    {
        var previousStatus = order.Status;
        try
        {
            order.SetStatus(status);
        }
        catch (InvalidOperationException exception)
        {
            throw new StoreConflictException(exception.Message);
        }

        if (order.Status != previousStatus)
        {
            if (status == OrderStatus.Cancelled)
            {
                foreach (var item in order.Items)
                {
                    var product = await FindProductAsync(item.ProductId, cancellationToken);
                    try
                    {
                        product.IncreaseStock(item.Quantity);
                    }
                    catch (OverflowException exception)
                    {
                        throw new StoreConflictException($"Cannot restock product '{product.Name}': {exception.Message}");
                    }
                }
            }

            repository.AddOrderStatusHistory(order.StatusHistory.OrderByDescending(history => history.Sequence).First());
        }

        return ToDto(order);
    }

    private async Task<Cart> GetOrCreateCartAsync(Guid customerId, CancellationToken cancellationToken)
    {
        if (customerId == Guid.Empty) throw new ArgumentException("Customer ID is required.", nameof(customerId));
        var cart = await repository.GetCartAsync(customerId, cancellationToken);
        if (cart is not null) return cart;
        if (!await repository.CustomerExistsAsync(customerId, cancellationToken))
            throw new StoreNotFoundException("Customer was not found.");
        cart = new Cart(customerId);
        repository.AddCart(cart);
        await repository.SaveChangesAsync(cancellationToken);
        return cart;
    }

    private async Task<Product> FindProductAsync(Guid id, CancellationToken cancellationToken) =>
        await repository.GetProductAsync(id, cancellationToken)
        ?? throw new StoreNotFoundException("Product was not found.");

    private async Task ValidateProductAsync(ProductInput input, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (!await repository.CategoryExistsAsync(input.CategoryId, cancellationToken))
            throw new StoreNotFoundException("Category was not found.");
        if (input.ProductTypeId is not Guid productTypeId || productTypeId == Guid.Empty) throw new StoreConflictException("A product type is required.");
        if (!await repository.ProductTypeBelongsToCategoryAsync(productTypeId, input.CategoryId, cancellationToken))
            throw new StoreConflictException("The selected product type does not belong to this category.");
        var definitions = await repository.GetProductTypeAttributesAsync(productTypeId, cancellationToken);
        var supplied = input.Attributes ?? [];
        if (supplied.Any(attribute => attribute is null || string.IsNullOrWhiteSpace(attribute.Name) || string.IsNullOrWhiteSpace(attribute.Value)))
            throw new StoreConflictException("Product characteristic names and values cannot be empty.");
        if (supplied.GroupBy(attribute => attribute.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
            throw new StoreConflictException("Product attributes must have unique names.");
        if (supplied.Any(attribute => !definitions.Any(definition => definition.Name.Equals(attribute.Name.Trim(), StringComparison.OrdinalIgnoreCase))))
            throw new StoreConflictException("Product attributes must be defined for the selected product type.");
        if (definitions.Any(definition => definition.IsRequired && !supplied.Any(attribute =>
                definition.Name.Equals(attribute.Name.Trim(), StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(attribute.Value))))
            throw new StoreConflictException("Fill in all required product characteristics.");
        if (await repository.SkuExistsAsync(input.Sku, exceptId, cancellationToken))
            throw new StoreConflictException("A product with this SKU already exists.");
    }

    private async Task<ProductInput> EnsureProductTypeAsync(ProductInput input, CancellationToken cancellationToken)
    {
        if (input.ProductTypeId is Guid productTypeId && productTypeId != Guid.Empty) return input;
        if (!await repository.CategoryExistsAsync(input.CategoryId, cancellationToken))
            throw new StoreNotFoundException("Category was not found.");
        return input with { ProductTypeId = await repository.GetOrCreateDefaultProductTypeIdAsync(input.CategoryId, cancellationToken) };
    }

    private static void ValidateQuery(ProductQuery query)
    {
        if (query.Page < 1) throw new ArgumentException("Page must be at least 1.", nameof(query));
        if (query.PageSize is < 1 or > 100) throw new ArgumentException("Page size must be between 1 and 100.", nameof(query));
        if ((long)(query.Page - 1) * query.PageSize > int.MaxValue) throw new ArgumentException("Page is out of range.", nameof(query));
        if (query.MinPrice < 0 || query.MaxPrice < 0) throw new ArgumentException("Price filters cannot be negative.", nameof(query));
        if (query.MinPrice is not null && query.MaxPrice is not null && query.MinPrice > query.MaxPrice)
            throw new ArgumentException("Minimum price cannot exceed maximum price.", nameof(query));
        if (query.MinRating is < 1 or > 5) throw new ArgumentException("Minimum rating must be between 1 and 5.", nameof(query));
        if (query.Sort is not (null or "popular" or "newest" or "price-asc" or "price-desc"))
            throw new ArgumentException("Unsupported product sort order.", nameof(query));
        if (query.Attributes?.Any(filter => string.IsNullOrWhiteSpace(filter.Key) ||
                filter.Value is null || filter.Value.Any(string.IsNullOrWhiteSpace)) == true)
            throw new ArgumentException("Attribute filters must contain names and non-empty values.", nameof(query));
    }

    private static ProductDto ToDto(Product product, ProductRatingSummary? rating = null)
    {
        var now = DateTimeOffset.UtcNow;
        return new(product.Id, product.Name, product.Description, product.PriceAt(now), product.CategoryId, product.Sku, product.StockQuantity, product.CreatedAt, product.ProductTypeId, product.ProductType?.Name, product.Brand, product.ImageUrl, product.OriginalPriceAt(now), product.IsFeatured, rating?.AverageRating ?? 0, rating?.ReviewCount ?? 0,
            product.DiscountStartsAt, product.DiscountEndsAt, product.OriginalPrice is { } original ? decimal.Round((1 - product.Price / original) * 100, 2) : null, product.OriginalPrice);
    }

    private static CartDto ToDto(Cart cart, DateTimeOffset? pricingAt = null)
    {
        var snapshot = pricingAt ?? DateTimeOffset.UtcNow;
        var items = cart.Items.Select(item =>
        {
            var price = item.Product?.PriceAt(snapshot) ?? item.UnitPrice;
            return new CartItemDto(item.Id, item.ProductId, item.Product?.Name ?? item.ProductName, price, item.Quantity,
                price * item.Quantity, item.Product?.StockQuantity ?? item.Quantity, price != item.UnitPrice ? item.UnitPrice : null);
        }).ToArray();
        return new CartDto(cart.Id, cart.CustomerId, items, items.Sum(item => item.LineTotal));
    }

    private static OrderDto ToDto(Order order) => new(order.Id, order.CustomerId, order.CreatedAt, order.Status.ToString(), order.RecipientName, order.Email, order.Phone, order.ShippingAddress,
        order.Items.Select(item => new OrderItemDto(item.ProductId, item.ProductName, item.UnitPrice, item.Quantity, item.LineTotal)).ToArray(), order.Total,
        order.StatusHistory.OrderBy(history => history.Sequence)
            .Select(history => new OrderStatusHistoryDto(history.Status.ToString(), history.ChangedAt)).ToArray(), order.CanBeCancelled,
        order.CarrierName, order.TrackingNumber, order.TrackingUrl,
        order.NovaPoshtaCityRef, order.NovaPoshtaCityName, order.NovaPoshtaWarehouseRef, order.NovaPoshtaWarehouseName,
        order.PaymentMethod, order.DeliveryCost, order.CashOnDeliveryFee);
}
