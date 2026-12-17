using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;
namespace ShopRag.Infrastructure.Persistence.Configurations;
internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("Orders"); builder.HasKey(order => order.Id);
        builder.Property(order => order.CreatedAt).IsRequired();
        builder.Property(order => order.Status).HasConversion<string>().HasMaxLength(24).IsRequired();
        builder.Property(order => order.RecipientName).HasMaxLength(200).IsRequired();
        builder.Property(order => order.Email).HasMaxLength(320).IsRequired();
        builder.Property(order => order.Phone).HasMaxLength(40).IsRequired();
        builder.Property(order => order.ShippingAddress).HasMaxLength(500).IsRequired();
        builder.Property(order => order.NovaPoshtaCityRef).HasMaxLength(36);
        builder.Property(order => order.NovaPoshtaCityName).HasMaxLength(200);
        builder.Property(order => order.NovaPoshtaWarehouseRef).HasMaxLength(36);
        builder.Property(order => order.NovaPoshtaWarehouseName).HasMaxLength(500);
        builder.Property(order => order.PaymentMethod).HasMaxLength(32);
        builder.Property(order => order.DeliveryCost).HasPrecision(18, 2);
        builder.Property(order => order.CashOnDeliveryFee).HasPrecision(18, 2);
        builder.Property(order => order.CarrierName).HasMaxLength(100);
        builder.Property(order => order.TrackingNumber).HasMaxLength(100);
        builder.Property(order => order.TrackingUrl).HasMaxLength(500);
        builder.HasOne(order => order.Customer).WithMany(customer => customer.Orders)
            .HasForeignKey(order => order.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(order => order.Items).WithOne(item => item.Order)
            .HasForeignKey(item => item.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(order => order.Items).HasField("_items").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(order => order.StatusHistory).WithOne(history => history.Order)
            .HasForeignKey(history => history.OrderId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(order => order.StatusHistory).HasField("_statusHistory").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
