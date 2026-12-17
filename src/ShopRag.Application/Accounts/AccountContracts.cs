namespace ShopRag.Application.Accounts;

public sealed record RegisterAccountInput(string Name, string Email, string Password);
public sealed record LoginAccountInput(string Email, string Password);
public sealed record UpdateAccountInput(string CurrentPassword, string Name, string? NewPassword);
public sealed record AccountProfile(Guid CustomerId, string Name, string Email);

/// <summary>Provides registration, credential verification, and customer profile access.</summary>
public interface IAccountService
{
    Task<AccountProfile> RegisterAsync(RegisterAccountInput input, CancellationToken cancellationToken);
    Task<AccountProfile?> AuthenticateAsync(LoginAccountInput input, CancellationToken cancellationToken);
    Task<AccountProfile?> GetProfileAsync(Guid customerId, CancellationToken cancellationToken);
    Task<AccountProfile?> UpdateProfileAsync(Guid customerId, UpdateAccountInput input, CancellationToken cancellationToken);
}

public sealed class AccountConflictException(string message) : Exception(message);
public sealed class AccountCredentialsException(string message) : Exception(message);
