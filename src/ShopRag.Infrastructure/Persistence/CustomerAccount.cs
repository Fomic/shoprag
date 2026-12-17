namespace ShopRag.Infrastructure.Persistence;

/// <summary>Authentication credentials associated with a store customer.</summary>
public sealed class CustomerAccount
{
    private CustomerAccount() { }

    public CustomerAccount(Guid customerId, string normalizedEmail)
    {
        CustomerId = customerId;
        NormalizedEmail = normalizedEmail;
    }

    public Guid CustomerId { get; private set; }
    public string NormalizedEmail { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public ShopRag.Domain.Entities.Customer Customer { get; private set; } = null!;

    public void SetPasswordHash(string passwordHash) =>
        PasswordHash = string.IsNullOrWhiteSpace(passwordHash)
            ? throw new ArgumentException("Password hash is required.", nameof(passwordHash))
            : passwordHash;
}
