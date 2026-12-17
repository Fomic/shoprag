using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class ProductTypeAttributeDefinitionConfiguration : IEntityTypeConfiguration<ProductTypeAttributeDefinition>
{
    public void Configure(EntityTypeBuilder<ProductTypeAttributeDefinition> builder)
    {
        builder.ToTable("ProductTypeAttributeDefinitions");
        builder.HasKey(definition => definition.Id);
        builder.Property(definition => definition.Name).HasMaxLength(100).IsRequired();
        builder.HasIndex(definition => new { definition.ProductTypeId, definition.Name }).IsUnique();
    }
}
