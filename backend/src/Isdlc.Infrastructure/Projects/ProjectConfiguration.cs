using Isdlc.Domain.Projects;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.Projects;

public class ProjectConfiguration : IEntityTypeConfiguration<Project>
{
    public void Configure(EntityTypeBuilder<Project> builder)
    {
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_Projects_Level", "[Level] BETWEEN 1 AND 3");
            t.HasCheckConstraint("CK_Projects_ResearchDays", "[ResearchDays] BETWEEN 1 AND 30");
        });

        builder.Property(x => x.Code).HasMaxLength(20);
        builder.Property(x => x.Name).HasMaxLength(200);
        builder.Property(x => x.Description).HasMaxLength(2000);
        builder.Property(x => x.CustomerName).HasMaxLength(200);
        builder.Property(x => x.RequesterName).HasMaxLength(200);
        builder.Property(x => x.RequesterContact).HasMaxLength(200);
        builder.Property(x => x.RequestChannelOther).HasMaxLength(200);
        builder.Property(x => x.Notes).HasMaxLength(2000);
        builder.Property(x => x.CustomValues); // nvarchar(max): the number of fields is up to the company
        builder.Property(x => x.RowVersion).IsRowVersion();

        // Each company numbers its own records (docs/multi-tenancy.md → Benzersizlik).
        builder.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        builder.HasIndex(x => x.Status);

        builder.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId);
        builder.HasOne(x => x.ParentProject).WithMany().HasForeignKey(x => x.ParentProjectId);

        builder.ConfigureAuditFields();
    }
}
