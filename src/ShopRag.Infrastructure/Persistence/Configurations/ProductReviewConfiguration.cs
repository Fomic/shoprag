using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class ProductReviewConfiguration : IEntityTypeConfiguration<ProductReview>
{
    public void Configure(EntityTypeBuilder<ProductReview> builder)
    {
        builder.ToTable("ProductReviews", table => table.HasCheckConstraint(
            "CK_ProductReviews_Rating", "\"Rating\" >= 1 AND \"Rating\" <= 5"));
        builder.HasKey(review => review.Id);
        builder.Property(review => review.Rating).IsRequired();
        builder.Property(review => review.Comment).HasMaxLength(2000).IsRequired();
        builder.Property(review => review.CreatedAt).IsRequired();
        builder.Property(review => review.UpdatedAt).IsRequired();
        builder.Property(review => review.StoreReply).HasMaxLength(2000);
        builder.HasIndex(review => new { review.CustomerId, review.ProductId }).IsUnique();
        builder.HasIndex(review => new { review.ProductId, review.CreatedAt });
        builder.HasOne(review => review.Product).WithMany(product => product.Reviews)
            .HasForeignKey(review => review.ProductId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(review => review.Customer).WithMany(customer => customer.Reviews)
            .HasForeignKey(review => review.CustomerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(review => review.Order).WithMany(order => order.Reviews)
            .HasForeignKey(review => review.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}
