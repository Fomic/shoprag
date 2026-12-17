using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Pgvector;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");
        builder.HasKey(product => product.Id);
        builder.Property(product => product.Name).HasMaxLength(200).IsRequired();
        builder.Property(product => product.Description).HasMaxLength(4000).IsRequired();
        builder.Property(product => product.Price).HasPrecision(18, 2).IsRequired();
        builder.Property(product => product.OriginalPrice).HasPrecision(18, 2);
        builder.Property(product => product.IsFeatured).IsRequired();
        builder.Property(product => product.Sku).HasMaxLength(100).IsRequired();
        builder.Property(product => product.Brand).HasMaxLength(200);
        builder.Property(product => product.ImageUrl).HasMaxLength(1000);
        builder.HasIndex(product => product.Sku).IsUnique();
        builder.Property(product => product.CreatedAt).IsRequired();
        var embedding = builder.Property(product => product.Embedding)
            .HasConversion(value => value == null ? null : new Vector(value), value => value == null ? null : value.ToArray())
            .HasColumnType("vector(1024)")
            .IsRequired(false);
        embedding.Metadata.SetValueComparer(new ValueComparer<float[]?>(
            (left, right) => ReferenceEquals(left, right) || (left != null && right != null && left.SequenceEqual(right)),
            value => value == null ? 0 : value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
            value => value == null ? null : value.ToArray()));
        builder.HasIndex(product => product.Embedding)
            .HasDatabaseName("IX_Products_Embedding_Hnsw_Cosine")
            .HasMethod("hnsw")
            .HasOperators("vector_cosine_ops");
        builder.HasOne(product => product.Category).WithMany(category => category.Products)
            .HasForeignKey(product => product.CategoryId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(product => product.ProductType).WithMany(type => type.Products)
            .HasForeignKey(product => product.ProductTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(product => product.Attributes).WithOne(attribute => attribute.Product)
            .HasForeignKey(attribute => attribute.ProductId).OnDelete(DeleteBehavior.Cascade);
    }
}
