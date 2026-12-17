using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class ReturnRequestConfiguration : IEntityTypeConfiguration<ReturnRequest>
{
    public void Configure(EntityTypeBuilder<ReturnRequest> builder)
    {
        builder.HasKey(request => request.Id);
        builder.HasIndex(request => new { request.Status, request.CreatedAt });
        builder.HasOne(request => request.Order).WithMany().HasForeignKey(request => request.OrderId);
        builder.Property(request => request.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(request => request.Reason).HasMaxLength(2000);
        builder.Property(request => request.ReviewNote).HasMaxLength(2000);
        builder.HasMany(request => request.Items).WithOne().HasForeignKey(item => item.ReturnRequestId);
        builder.Navigation(request => request.Items).HasField("_items").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ReturnRequestItemConfiguration : IEntityTypeConfiguration<ReturnRequestItem>
{
    public void Configure(EntityTypeBuilder<ReturnRequestItem> builder)
    {
        builder.HasKey(item => new { item.ReturnRequestId, item.ProductId });
        builder.Property(item => item.ProductName).HasMaxLength(200);
    }
}
