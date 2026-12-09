using Isdlc.Domain.Integrations;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Isdlc.Infrastructure.Integrations;

public class AzureDevOpsConnectionConfiguration : IEntityTypeConfiguration<AzureDevOpsConnection>
{
    public void Configure(EntityTypeBuilder<AzureDevOpsConnection> builder)
    {
        builder.Property(x => x.OrganizationUrl).HasMaxLength(AzureDevOpsConnection.OrganizationUrlMaxLength);
        builder.Property(x => x.EncryptedToken).HasMaxLength(AzureDevOpsConnection.EncryptedTokenMaxLength);
        builder.Property(x => x.TokenHint).HasMaxLength(AzureDevOpsConnection.TokenHintLength);
        builder.Property(x => x.LastError).HasMaxLength(AzureDevOpsConnection.LastErrorMaxLength);

        // One connection per company.
        builder.HasIndex(x => x.TenantId).IsUnique();

        builder.HasOne(x => x.ActorUser).WithMany().HasForeignKey(x => x.ActorUserId);

        builder.ConfigureAuditFields();
    }
}
