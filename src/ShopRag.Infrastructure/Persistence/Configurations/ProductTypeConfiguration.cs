using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class ProductTypeConfiguration : IEntityTypeConfiguration<ProductType>
{
    public void Configure(EntityTypeBuilder<ProductType> builder)
    {
        builder.ToTable("ProductTypes");
        builder.HasKey(type => type.Id);
        builder.Property(type => type.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(type => new { type.CategoryId, type.Name }).IsUnique();
        builder.HasOne(type => type.Category).WithMany(category => category.ProductTypes)
            .HasForeignKey(type => type.CategoryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(type => type.AttributeDefinitions).WithOne(definition => definition.ProductType)
            .HasForeignKey(definition => definition.ProductTypeId).OnDelete(DeleteBehavior.Cascade);
    }
}
