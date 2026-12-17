using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class OrderStatusHistoryConfiguration : IEntityTypeConfiguration<OrderStatusHistory>
{
    public void Configure(EntityTypeBuilder<OrderStatusHistory> builder)
    {
        builder.ToTable("OrderStatusHistory");
        builder.HasKey(history => history.Id);
        builder.Property(history => history.Status).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.Property(history => history.ChangedAt).IsRequired();
        builder.Property(history => history.Sequence).IsRequired();
        builder.HasIndex(history => new { history.OrderId, history.Sequence }).IsUnique();
    }
}
