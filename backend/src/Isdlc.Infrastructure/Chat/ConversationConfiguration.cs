using Isdlc.Domain.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.Chat;

public class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.Property(x => x.Title).HasMaxLength(Conversation.MaxTitleLength);
        builder.Property(x => x.DirectKey).HasMaxLength(Conversation.MaxDirectKeyLength);

        // Two people have one direct conversation, a project one group (docs/chat.md → 1).
        builder.HasIndex(x => new { x.TenantId, x.DirectKey }).IsUnique().HasFilter("[DirectKey] IS NOT NULL");
        builder.HasIndex(x => new { x.TenantId, x.ProjectId }).IsUnique().HasFilter("[Kind] = 'Project'");

        builder.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId);
        builder.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedById);
    }
}
