using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class WishlistItemConfiguration : IEntityTypeConfiguration<WishlistItem>
{
    public void Configure(EntityTypeBuilder<WishlistItem> builder)
    {
        builder.ToTable("WishlistItems");
        builder.HasKey(item => new { item.CustomerId, item.ProductId });
        builder.Property(item => item.CreatedAt).IsRequired();
        builder.HasOne(item => item.Customer).WithMany(customer => customer.WishlistItems)
            .HasForeignKey(item => item.CustomerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(item => item.Product).WithMany().HasForeignKey(item => item.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}
