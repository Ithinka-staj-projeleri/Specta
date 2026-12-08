using Isdlc.Domain.Projects;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.Projects;

public class ProjectAssigneeConfiguration : IEntityTypeConfiguration<ProjectAssignee>
{
    public void Configure(EntityTypeBuilder<ProjectAssignee> builder)
    {
        builder.HasIndex(x => new { x.ProjectId, x.UserId }).IsUnique();
        builder.HasIndex(x => x.UserId);

        builder.HasOne(x => x.Project).WithMany(x => x.Assignees).HasForeignKey(x => x.ProjectId);
        builder.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId);

        builder.ConfigureAuditFields();
    }
}
