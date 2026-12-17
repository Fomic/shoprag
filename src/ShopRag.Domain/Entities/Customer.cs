namespace ShopRag.Domain.Entities;

/// <summary>A store customer.</summary>
public sealed class Customer
{
    private Customer() { }
    public Customer(string name, string email)
    {
        Id = Guid.NewGuid();
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Customer name is required.", nameof(name)) : name.Trim();
        Email = string.IsNullOrWhiteSpace(email) ? throw new ArgumentException("Customer email is required.", nameof(email)) : email.Trim();
    }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public Cart? Cart { get; private set; }
    public ICollection<Order> Orders { get; private set; } = new List<Order>();
    public ICollection<ProductReview> Reviews { get; private set; } = new List<ProductReview>();
    public ICollection<WishlistItem> WishlistItems { get; private set; } = new List<WishlistItem>();

    /// <summary>Changes the customer's display name.</summary>
    public void ChangeName(string name) =>
        Name = string.IsNullOrWhiteSpace(name)
            ? throw new ArgumentException("Customer name is required.", nameof(name))
            : name.Trim();
}
