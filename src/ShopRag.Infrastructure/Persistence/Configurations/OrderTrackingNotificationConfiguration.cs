using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class OrderTrackingNotificationConfiguration : IEntityTypeConfiguration<OrderTrackingNotification>
{
    public void Configure(EntityTypeBuilder<OrderTrackingNotification> builder)
    {
        builder.HasKey(notification => new { notification.OrderId, notification.TrackingNumber });
        builder.Property(notification => notification.TrackingNumber).HasMaxLength(100);
        builder.HasIndex(notification => notification.AvailableAt).HasFilter("\"SentAt\" IS NULL");
        builder.HasOne(notification => notification.Order).WithMany()
            .HasForeignKey(notification => notification.OrderId).OnDelete(DeleteBehavior.Cascade);
    }
}
