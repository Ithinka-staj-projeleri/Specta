using Isdlc.Domain.WorkItems;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.WorkItems;

public class WorkItemConfiguration : IEntityTypeConfiguration<WorkItem>
{
    public void Configure(EntityTypeBuilder<WorkItem> builder)
    {
        builder.Property(x => x.Code).HasMaxLength(20);
        builder.Property(x => x.Title).HasMaxLength(300);
        builder.Property(x => x.Description).HasMaxLength(10000);

        // Codes increase within a project; two items saved at the same time cannot get the same code.
        builder.HasIndex(x => new { x.ProjectId, x.Code }).IsUnique();
        builder.HasIndex(x => new { x.ProjectId, x.MilestoneId, x.SortOrder });

        builder.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId);
        builder.HasOne(x => x.Milestone).WithMany().HasForeignKey(x => x.MilestoneId);
        builder.HasOne(x => x.Requirement).WithMany(r => r.WorkItems).HasForeignKey(x => x.RequirementId);

        builder.ConfigureAuditFields();
    }
}
