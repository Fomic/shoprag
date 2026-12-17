using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;
namespace ShopRag.Infrastructure.Persistence.Configurations;
internal sealed class ProductAttributeConfiguration : IEntityTypeConfiguration<ProductAttribute>
{
    public void Configure(EntityTypeBuilder<ProductAttribute> builder)
    {
        builder.ToTable("ProductAttributes"); builder.HasKey(attribute => attribute.Id);
        builder.Property(attribute => attribute.Name).HasMaxLength(100).IsRequired();
        builder.Property(attribute => attribute.Value).HasMaxLength(500).IsRequired();
        builder.HasIndex(attribute => new { attribute.ProductId, attribute.Name }).IsUnique();
    }
}
