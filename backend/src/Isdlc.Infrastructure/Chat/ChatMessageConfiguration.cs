using Isdlc.Domain.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.Chat;

public class ChatMessageConfiguration : IEntityTypeConfiguration<ChatMessage>
{
    public void Configure(EntityTypeBuilder<ChatMessage> builder)
    {
        builder.Property(x => x.Text).HasMaxLength(ChatMessage.MaxStoredTextLength);

        // A conversation's messages are read newest first, a page at a time (beforeId).
        builder.HasIndex(x => new { x.ConversationId, x.Id });

        builder.HasOne(x => x.Conversation).WithMany().HasForeignKey(x => x.ConversationId);
        builder.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId);
    }
}
