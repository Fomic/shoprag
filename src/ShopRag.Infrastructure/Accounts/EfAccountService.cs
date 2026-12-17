using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ShopRag.Application.Accounts;
using ShopRag.Domain.Entities;
using ShopRag.Infrastructure.Persistence;

namespace ShopRag.Infrastructure.Accounts;

/// <summary>Persists customer credentials and verifies passwords with ASP.NET Core's password hasher.</summary>
public sealed class EfAccountService(
    ShopDbContext dbContext,
    IPasswordHasher<CustomerAccount> passwordHasher) : IAccountService
{
    public async Task<AccountProfile> RegisterAsync(RegisterAccountInput input, CancellationToken cancellationToken)
    {
        var email = input.Email.Trim();
        var normalizedEmail = NormalizeEmail(email);
        if (await dbContext.CustomerAccounts.AnyAsync(account => account.NormalizedEmail == normalizedEmail, cancellationToken))
            throw new AccountConflictException("An account with this email already exists.");

        var customer = new Customer(input.Name, email);
        var account = new CustomerAccount(customer.Id, normalizedEmail);
        account.SetPasswordHash(passwordHasher.HashPassword(account, input.Password));
        dbContext.Customers.Add(customer);
        dbContext.CustomerAccounts.Add(account);
        await dbContext.SaveChangesAsync(cancellationToken);
        return ToProfile(customer);
    }

    public async Task<AccountProfile?> AuthenticateAsync(LoginAccountInput input, CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(input.Email);
        var account = await dbContext.CustomerAccounts.Include(account => account.Customer)
            .SingleOrDefaultAsync(account => account.NormalizedEmail == normalizedEmail, cancellationToken);
        if (account is null) return null;

        var verification = passwordHasher.VerifyHashedPassword(account, account.PasswordHash, input.Password);
        if (verification == PasswordVerificationResult.Failed) return null;
        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            account.SetPasswordHash(passwordHasher.HashPassword(account, input.Password));
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return ToProfile(account.Customer);
    }

    public async Task<AccountProfile?> GetProfileAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var account = await dbContext.CustomerAccounts.AsNoTracking().Include(account => account.Customer)
            .SingleOrDefaultAsync(account => account.CustomerId == customerId, cancellationToken);
        return account is null ? null : ToProfile(account.Customer);
    }

    public async Task<AccountProfile?> UpdateProfileAsync(Guid customerId, UpdateAccountInput input, CancellationToken cancellationToken)
    {
        var account = await dbContext.CustomerAccounts.Include(account => account.Customer)
            .SingleOrDefaultAsync(account => account.CustomerId == customerId, cancellationToken);
        if (account is null) return null;

        if (passwordHasher.VerifyHashedPassword(account, account.PasswordHash, input.CurrentPassword) == PasswordVerificationResult.Failed)
            throw new AccountCredentialsException("The current password is incorrect.");

        account.Customer.ChangeName(input.Name);
        if (!string.IsNullOrWhiteSpace(input.NewPassword))
            account.SetPasswordHash(passwordHasher.HashPassword(account, input.NewPassword));

        await dbContext.SaveChangesAsync(cancellationToken);
        return ToProfile(account.Customer);
    }

    private static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();
    private static AccountProfile ToProfile(Customer customer) => new(customer.Id, customer.Name, customer.Email);
}
