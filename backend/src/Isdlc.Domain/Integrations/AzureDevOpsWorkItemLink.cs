using Isdlc.Domain.Common;
using Isdlc.Domain.WorkItems;

namespace Isdlc.Domain.Integrations;

/// <summary>Where a work item stands with Azure DevOps; computed, not saved (docs/azure-devops.md → 2).</summary>
public enum AzureDevOpsSyncStatus
{
    /// <summary>Changed in Specta, not written to Azure yet.</summary>
    Pending,

    Synced,

    /// <summary>Gave up; sent again only by hand.</summary>
    Failed,

    /// <summary>The project is no longer linked to the Azure project this item belongs to.</summary>
    Paused,
}

/// <summary>
/// A work item's counterpart in Azure Boards. Not audited: every synchronization would write a row, and the work item's
/// own changes are audited anyway. Contract: docs/azure-devops.md → 3, 5.
/// </summary>
/// <remarks>
/// "Needs sending" is two counters, not a flag: a request raises ChangeCount (AzureDevOpsChangeInterceptor) while the
/// synchronization writes PushedChangeCount, and each saves only its own column. A change made while an item is being sent
/// therefore stays pending instead of being overwritten.
/// </remarks>
public class AzureDevOpsWorkItemLink : AuditableEntity, ITenantOwned
{
    public const int UrlMaxLength = 500;
    public const int ExternalStateMaxLength = 128;
    public const int LastErrorMaxLength = 1000;

    /// <summary>Failed sends in a row before the link is given up (Failed).</summary>
    public const int MaxAttempts = 5;

    public int Id { get; set; }

    public int TenantId { get; set; }

    public int ProjectId { get; set; }

    /// <summary>Unique: a work item has at most one counterpart.</summary>
    public int WorkItemId { get; set; }

    public WorkItem WorkItem { get; set; } = null!;

    /// <summary>The Azure project the item belongs to; while the project is linked elsewhere (or not at all) it is Paused.</summary>
    public Guid AzureProjectId { get; set; }

    /// <summary>The Azure work item's number; empty until it is first opened there.</summary>
    public int? ExternalId { get; set; }

    /// <summary>The Azure work item's web address.</summary>
    public string? ExternalUrl { get; set; }

    /// <summary>The last revision Specta wrote or read.</summary>
    public int? ExternalRevision { get; set; }

    /// <summary>The state's name in Azure ("Active", "Doing"...).</summary>
    public string? ExternalState { get; set; }

    /// <summary>Raised on every change of a synchronized field in Specta.</summary>
    public int ChangeCount { get; set; }

    /// <summary>The ChangeCount last written to Azure; lower than ChangeCount means "to be sent".</summary>
    public int PushedChangeCount { get; set; }

    public bool IsFailed { get; set; }

    /// <summary>Failed sends in a row.</summary>
    public int Attempts { get; set; }

    public DateTime? LastSyncedAt { get; set; }

    /// <summary>In Turkish, shown on the work item.</summary>
    public string? LastError { get; set; }
}
