using Isdlc.Domain.Projects;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.Projects;

public class RequestDecisionConfiguration : IEntityTypeConfiguration<RequestDecision>
{
    public void Configure(EntityTypeBuilder<RequestDecision> builder)
    {
        builder.Property(x => x.Explanation).HasMaxLength(2000);

        // Decisions are read per project, newest first.
        builder.HasIndex(x => new { x.ProjectId, x.DecisionDate });

        builder.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId);

        builder.ConfigureAuditFields();
    }
}
