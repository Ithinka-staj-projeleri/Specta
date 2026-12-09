using Isdlc.Domain.Common;
using Isdlc.Domain.Projects;

namespace Isdlc.Domain.Integrations;

/// <summary>
/// The Azure DevOps project a Specta project is linked to; new work items of the project are opened there too. Never
/// deleted: removing the link makes it inactive. Contract: docs/azure-devops.md → 3, 6.2.
/// </summary>
public class AzureDevOpsProjectLink : AuditableEntity, IAudited, IProjectRecord, ITenantOwned
{
    public const int AzureProjectNameMaxLength = 64;
    public const int WorkItemTypeMaxLength = 128;
    public const int AreaPathMaxLength = 256;

    public int Id { get; set; }

    public int TenantId { get; set; }

    /// <summary>Unique: a project is linked to at most one Azure DevOps project.</summary>
    public int ProjectId { get; set; }

    public Project Project { get; set; } = null!;

    /// <summary>Azure's id of the project; stays the same when the project is renamed there.</summary>
    public Guid AzureProjectId { get; set; }

    /// <summary>For display.</summary>
    public string AzureProjectName { get; set; } = string.Empty;

    /// <summary>The work item type new items are opened as ("Task", "Issue", "Product Backlog Item"...).</summary>
    public string WorkItemType { get; set; } = string.Empty;

    /// <summary>Empty: the Azure project's default area.</summary>
    public string? AreaPath { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>The last time changes were read from Azure (I4).</summary>
    public DateTime? LastSyncedAt { get; set; }
}
