using Isdlc.Domain.KnowledgeBase;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.KnowledgeBase;

public class KnowledgeDocumentConfiguration : IEntityTypeConfiguration<KnowledgeDocument>
{
    public void Configure(EntityTypeBuilder<KnowledgeDocument> builder)
    {
        builder.Property(x => x.Title).HasMaxLength(KnowledgeDocument.MaxTitleLength);
        builder.Property(x => x.FileName).HasMaxLength(255);
        builder.Property(x => x.ContentType).HasMaxLength(100);
        builder.Property(x => x.StorageKey).HasMaxLength(300);
        builder.Property(x => x.EmbeddingModel).HasMaxLength(100);

        // A key is written once; two records never point at the same file.
        builder.HasIndex(x => x.StorageKey).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.RemovedAt });

        builder.HasOne(x => x.RemovedBy).WithMany().HasForeignKey(x => x.RemovedById);

        builder.ConfigureAuditFields();
    }
}
