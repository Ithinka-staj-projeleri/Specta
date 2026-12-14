using Isdlc.Domain.Automations;
using Isdlc.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.Automations;

public class AutomationSettingConfiguration : IEntityTypeConfiguration<AutomationSetting>
{
    public void Configure(EntityTypeBuilder<AutomationSetting> builder)
    {
        builder.HasIndex(x => new { x.TenantId, x.Kind }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UpdatedById);
    }
}

public class AutomationRunConfiguration : IEntityTypeConfiguration<AutomationRun>
{
    public void Configure(EntityTypeBuilder<AutomationRun> builder)
    {
        builder.Property(x => x.LastError).HasMaxLength(AutomationRun.MaxErrorLength);
        builder.Property(x => x.ModelName).HasMaxLength(AutomationRun.MaxModelLength);
        builder.Property(x => x.RowVersion).IsRowVersion();

        // One run per kind and record. Not filtered: a request's runs (no meeting) are unique by project too.
        builder.HasIndex(x => new { x.Kind, x.ProjectId, x.MeetingId }).IsUnique().HasFilter(null);
        // The worker finds the pending runs; the menu lists a company's runs, newest first.
        builder.HasIndex(x => new { x.TenantId, x.Status });
        builder.HasIndex(x => new { x.TenantId, x.CreatedAt });

        builder.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId);
        builder.HasOne(x => x.Meeting).WithMany().HasForeignKey(x => x.MeetingId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ResolvedById);
    }
}
