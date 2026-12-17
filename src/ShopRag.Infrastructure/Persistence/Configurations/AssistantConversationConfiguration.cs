using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ShopRag.Domain.Entities;

namespace ShopRag.Infrastructure.Persistence.Configurations;

internal sealed class AssistantConversationConfiguration : IEntityTypeConfiguration<AssistantConversation>
{
    public void Configure(EntityTypeBuilder<AssistantConversation> builder)
    {
        builder.ToTable("AssistantConversations");
        builder.HasKey(conversation => conversation.Id);
        builder.Property(conversation => conversation.OwnerKey).HasMaxLength(80).IsRequired();
        builder.HasIndex(conversation => conversation.OwnerKey).IsUnique();
    }
}
