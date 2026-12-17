using FluentValidation;
using ShopRag.Application.Store;

namespace ShopRag.Api.Validation;

public sealed class ProductInputValidator : AbstractValidator<ProductInput>
{
    public ProductInputValidator()
    {
        RuleFor(input => input.Name).NotEmpty().MaximumLength(200);
        RuleFor(input => input.Description).NotNull().MaximumLength(4000);
        RuleFor(input => input.Price).GreaterThan(0);
        RuleFor(input => input.OriginalPrice)
            .GreaterThan(input => input.Price)
            .When(input => input.OriginalPrice.HasValue)
            .WithMessage("Original price must be greater than the current price.");
        RuleFor(input => input.CategoryId).NotEmpty();
        RuleFor(input => input.Sku).NotEmpty().MaximumLength(100);
        RuleFor(input => input.StockQuantity).GreaterThanOrEqualTo(0);
    }
}

public sealed class CartItemInputValidator : AbstractValidator<CartItemInput>
{
    public CartItemInputValidator()
    {
        RuleFor(input => input.ProductId).NotEmpty();
        RuleFor(input => input.Quantity).GreaterThan(0);
    }
}

public sealed class CheckoutDetailsValidator : AbstractValidator<CheckoutDetails>
{
    public CheckoutDetailsValidator()
    {
        RuleFor(input => input.RecipientName).NotEmpty().MaximumLength(200);
        RuleFor(input => input.Email).NotEmpty().EmailAddress().MaximumLength(320);
        RuleFor(input => input.Phone).NotEmpty().Matches(@"^\+?[0-9\s()-]{10,20}$").MaximumLength(40);
        RuleFor(input => input.ShippingAddress).NotEmpty().MaximumLength(500);
        RuleFor(input => input.NovaPoshtaCityRef).NotEmpty().Must(value => Guid.TryParse(value, out _)).MaximumLength(36).When(HasNovaPoshtaDestination);
        RuleFor(input => input.NovaPoshtaCityName).NotEmpty().MaximumLength(200).When(HasNovaPoshtaDestination);
        RuleFor(input => input.NovaPoshtaWarehouseRef).NotEmpty().Must(value => Guid.TryParse(value, out _)).MaximumLength(36).When(HasNovaPoshtaDestination);
        RuleFor(input => input.NovaPoshtaWarehouseName).NotEmpty().MaximumLength(500).When(HasNovaPoshtaDestination);
    }

    private static bool HasNovaPoshtaDestination(CheckoutDetails input) =>
        input.NovaPoshtaCityRef is not null || input.NovaPoshtaCityName is not null ||
        input.NovaPoshtaWarehouseRef is not null || input.NovaPoshtaWarehouseName is not null;
}
