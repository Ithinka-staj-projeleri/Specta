using Isdlc.Domain.Common;
using Isdlc.Domain.Identity;

namespace Isdlc.Domain.Integrations;

/// <summary>
/// The company's Azure DevOps organization and its access token (PAT); one per company. The token is kept only encrypted
/// and never leaves the API. Not a project record, so it is not audited. Contract: docs/azure-devops.md → 3.
/// </summary>
public class AzureDevOpsConnection : AuditableEntity, ITenantOwned
{
    public const int OrganizationUrlMaxLength = 200;
    public const int EncryptedTokenMaxLength = 4000;
    public const int TokenHintLength = 4;
    public const int LastErrorMaxLength = 1000;

    public int Id { get; set; }

    /// <summary>Unique: a company has at most one connection.</summary>
    public int TenantId { get; set; }

    /// <summary>"https://dev.azure.com/{org}" or "https://{org}.visualstudio.com", without a trailing slash.</summary>
    public string OrganizationUrl { get; set; } = string.Empty;

    /// <summary>The PAT, encrypted by ISecretProtector. Never returned by the API, never logged.</summary>
    public string EncryptedToken { get; set; } = string.Empty;

    /// <summary>The token's last four characters, so the screen can tell which token is saved.</summary>
    public string TokenHint { get; set; } = string.Empty;

    /// <summary>Off: no synchronization runs for the company.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// The company administrator who last saved the connection; the background synchronization writes changes coming from
    /// Azure as this user (docs/azure-devops.md → 5.3).
    /// </summary>
    public int ActorUserId { get; set; }

    public User? ActorUser { get; set; }

    /// <summary>When the connection last worked.</summary>
    public DateTime? LastCheckedAt { get; set; }

    /// <summary>
    /// Start of the last run that read every linked project's changes from Azure; the next run reads the items changed since
    /// (one minute earlier, for the clocks). Kept here and not on the project link, which is audited.
    /// </summary>
    public DateTime? LastPulledAt { get; set; }

    /// <summary>The last problem, in Turkish, shown on the settings screen; empty when the connection works.</summary>
    public string? LastError { get; set; }
}
