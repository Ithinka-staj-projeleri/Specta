using Isdlc.Domain.Requirements;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.Requirements;

public class RequirementTypeConfiguration : IEntityTypeConfiguration<RequirementType>
{
    public void Configure(EntityTypeBuilder<RequirementType> builder)
    {
        builder.Property(x => x.Name).HasMaxLength(RequirementType.MaxNameLength);

        // Names are unique within a company.
        builder.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();

        builder.ConfigureAuditFields();
    }
}
