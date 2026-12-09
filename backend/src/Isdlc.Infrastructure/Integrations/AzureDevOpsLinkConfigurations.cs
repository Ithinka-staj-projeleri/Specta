using Isdlc.Domain.Integrations;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.Integrations;

public class AzureDevOpsProjectLinkConfiguration : IEntityTypeConfiguration<AzureDevOpsProjectLink>
{
    public void Configure(EntityTypeBuilder<AzureDevOpsProjectLink> builder)
    {
        builder.Property(x => x.AzureProjectName).HasMaxLength(AzureDevOpsProjectLink.AzureProjectNameMaxLength);
        builder.Property(x => x.WorkItemType).HasMaxLength(AzureDevOpsProjectLink.WorkItemTypeMaxLength);
        builder.Property(x => x.AreaPath).HasMaxLength(AzureDevOpsProjectLink.AreaPathMaxLength);

        builder.HasIndex(x => x.ProjectId).IsUnique();
        builder.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId);

        builder.ConfigureAuditFields();
    }
}

public class AzureDevOpsWorkItemLinkConfiguration : IEntityTypeConfiguration<AzureDevOpsWorkItemLink>
{
    public void Configure(EntityTypeBuilder<AzureDevOpsWorkItemLink> builder)
    {
        builder.Property(x => x.ExternalUrl).HasMaxLength(AzureDevOpsWorkItemLink.UrlMaxLength);
        builder.Property(x => x.ExternalState).HasMaxLength(AzureDevOpsWorkItemLink.ExternalStateMaxLength);
        builder.Property(x => x.LastError).HasMaxLength(AzureDevOpsWorkItemLink.LastErrorMaxLength);

        builder.HasIndex(x => x.WorkItemId).IsUnique();
        builder.HasIndex(x => x.ProjectId);
        // Two companies may connect the same organization, so the number is unique only within a company.
        builder.HasIndex(x => new { x.TenantId, x.ExternalId }).IsUnique().HasFilter("[ExternalId] IS NOT NULL");

        builder.HasOne(x => x.WorkItem).WithMany().HasForeignKey(x => x.WorkItemId);
        builder.HasOne<Domain.Projects.Project>().WithMany().HasForeignKey(x => x.ProjectId);

        builder.ConfigureAuditFields();
    }
}
