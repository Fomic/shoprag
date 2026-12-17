using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfirmationNotificationConfiguration : IEntityTypeConfiguration<OrderConfirmationNotification>
{
    public void Configure(EntityTypeBuilder<OrderConfirmationNotification> builder)
    {
        builder.HasKey(notification => notification.OrderId);
        builder.HasIndex(notification => notification.AvailableAt).HasFilter("\"SentAt\" IS NULL");
        builder.HasOne(notification => notification.Order).WithOne()
            .HasForeignKey<OrderConfirmationNotification>(notification => notification.OrderId);
    }
}
