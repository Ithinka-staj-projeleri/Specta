namespace Isdlc.Application.Integrations;

/// <summary>
/// One run of sending: how many items were written to Azure, how many were given up, and why the run stopped early
/// (Blocked: no usable connection, the token was refused...; nothing more is sent for the company until it is fixed).
/// </summary>
public record AzureDevOpsPushSummary(int Pushed, int Failed, string? Blocked = null);

/// <summary>One run of pulling: how many tasks took a change from Azure, and why the run stopped early.</summary>
public record AzureDevOpsPullSummary(int Pulled, string? Blocked = null);

/// <summary>
/// Writes pending work items of the current company to Azure DevOps (docs/azure-devops.md → 5.1, 5.2). Run by the
/// background worker for every company, and by "Şimdi eşitle" / "Yeniden gönder" for one project or item. Checks no
/// permission: callers do.
/// </summary>
public interface IAzureDevOpsSyncService
{
    /// <summary>Sends pending items, at most a batch per run; only the project's or the item's when given.</summary>
    Task<AzureDevOpsPushSummary> PushPendingAsync(int? projectId, int? workItemId, CancellationToken cancellationToken);

    /// <summary>
    /// Writes Azure's changes into the linked tasks (docs/azure-devops.md → 4, 5.2 step 3); only the project's when given.
    /// Runs before sending, so a later change in Azure is not overwritten by an earlier one in Specta.
    /// </summary>
    Task<AzureDevOpsPullSummary> PullAsync(int? projectId, CancellationToken cancellationToken);
}
