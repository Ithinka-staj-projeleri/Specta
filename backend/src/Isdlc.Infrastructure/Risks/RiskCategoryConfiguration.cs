using Isdlc.Domain.Risks;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.Risks;

public class RiskCategoryConfiguration : IEntityTypeConfiguration<RiskCategory>
{
    public void Configure(EntityTypeBuilder<RiskCategory> builder)
    {
        builder.Property(x => x.Name).HasMaxLength(RiskCategory.MaxNameLength);

        // Names are unique within a company.
        builder.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();

        builder.ConfigureAuditFields();
    }
}
