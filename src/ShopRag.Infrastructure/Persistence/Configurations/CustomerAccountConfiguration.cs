using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class CustomerAccountConfiguration : IEntityTypeConfiguration<CustomerAccount>
{
    public void Configure(EntityTypeBuilder<CustomerAccount> builder)
    {
        builder.ToTable("CustomerAccounts");
        builder.HasKey(account => account.CustomerId);
        builder.Property(account => account.NormalizedEmail).HasMaxLength(320).IsRequired();
        builder.Property(account => account.PasswordHash).HasMaxLength(512).IsRequired();
        builder.HasIndex(account => account.NormalizedEmail).IsUnique();
        builder.HasOne(account => account.Customer).WithOne()
            .HasForeignKey<CustomerAccount>(account => account.CustomerId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
