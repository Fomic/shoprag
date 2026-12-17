using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;
namespace ShopRag.Infrastructure.Persistence.Configurations;
internal sealed class CartConfiguration : IEntityTypeConfiguration<Cart>
{
    public void Configure(EntityTypeBuilder<Cart> builder)
    {
        builder.ToTable("Carts"); builder.HasKey(cart => cart.Id);
        builder.HasIndex(cart => cart.CustomerId).IsUnique();
        builder.HasOne(cart => cart.Customer).WithOne(customer => customer.Cart)
            .HasForeignKey<Cart>(cart => cart.CustomerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(cart => cart.Items).WithOne(item => item.Cart)
            .HasForeignKey(item => item.CartId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(cart => cart.Items).HasField("_items").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
