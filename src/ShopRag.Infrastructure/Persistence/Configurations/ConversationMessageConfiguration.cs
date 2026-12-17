using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class ConversationMessageConfiguration : IEntityTypeConfiguration<ConversationMessage>
{
    public void Configure(EntityTypeBuilder<ConversationMessage> builder)
    {
        builder.ToTable("ConversationMessages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.Role).HasMaxLength(20).IsRequired();
        builder.Property(message => message.Content).HasMaxLength(12000).IsRequired();
        builder.Property(message => message.CreatedAt).IsRequired();
        builder.Property(message => message.ProductLinksJson).HasColumnType("jsonb");
        builder.HasOne<AssistantConversation>().WithMany().HasForeignKey(message => message.ConversationId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(message => new { message.ConversationId, message.CreatedAt });
        builder.HasIndex(message => new { message.ConversationId, message.RequestId, message.Role }).IsUnique();
    }
}
