namespace Isdlc.Application.Integrations;

/// <summary>What Azure DevOps said to a connection check.</summary>
public enum AzureDevOpsCheckResult
{
    Ok,

    /// <summary>The token was refused: wrong, expired or without the needed scopes (401, 403, or a redirect to sign-in).</summary>
    Unauthorized,

    /// <summary>No such organization.</summary>
    NotFound,

    /// <summary>No answer, a timeout or a server error.</summary>
    Unavailable,
}

/// <summary>How an Azure DevOps call ended (docs/azure-devops.md → 5.4).</summary>
public enum AzureDevOpsOutcome
{
    Ok,

    /// <summary>The token was refused (401, 403, a redirect to sign-in).</summary>
    Unauthorized,

    NotFound,

    /// <summary>400: Azure refused the content (a required field, an unknown state or person); Message says why.</summary>
    Rejected,

    /// <summary>No answer, a timeout, 429 or a server error; worth trying again later.</summary>
    Unavailable,
}

public record AzureDevOpsResult<T>(AzureDevOpsOutcome Outcome, T? Value = default, string? Message = null)
{
    public static AzureDevOpsResult<T> Success(T value) => new(AzureDevOpsOutcome.Ok, value);
}

public record AzureDevOpsProject(Guid Id, string Name);

/// <summary>A state of a work item type; Category is Azure's fixed one (Proposed, InProgress, Resolved, Completed, Removed).</summary>
public record AzureDevOpsState(string Name, string Category);

/// <summary>States in Azure's order; HasPriority: the type has Microsoft.VSTS.Common.Priority.</summary>
public record AzureDevOpsWorkItemType(string Name, IReadOnlyList<AzureDevOpsState> States, bool HasPriority);

/// <summary>
/// The fields Specta writes. Priority null: not sent. AssignedTo is an e-mail address; null clears it on an update and is
/// left out when an item is opened. Description, area and tags are sent only when an item is opened.
/// </summary>
public record AzureDevOpsWorkItemFields(
    string Title,
    string State,
    int? Priority,
    string? AssignedTo,
    string? DescriptionHtml = null,
    string? AreaPath = null,
    string? Tags = null);

/// <summary>An Azure work item as Azure returned it after a write.</summary>
public record AzureDevOpsWorkItem(int Id, int Revision, string? State, string? Url);

/// <summary>
/// An Azure work item as Specta reads it when pulling. Priority is null when the field is empty or the type has none;
/// AssignedTo is the person's sign-in address (uniqueName), usually the e-mail. ChangedDate is UTC.
/// </summary>
public record AzureDevOpsWorkItemSnapshot(
    int Id,
    int Revision,
    string WorkItemType,
    string Title,
    string State,
    int? Priority,
    string? AssignedTo,
    DateTime ChangedDate);

/// <summary>
/// Calls the Azure DevOps REST API (api-version 7.1). Each call gets the company's organization and token; nothing is kept
/// between calls. Tests use a fake: they never call Azure. Contract: docs/azure-devops.md → 5, 8.
/// </summary>
public interface IAzureDevOpsClient
{
    /// <summary>Reads one project to see whether the organization exists and accepts the token.</summary>
    Task<AzureDevOpsCheckResult> CheckConnectionAsync(string organizationUrl, string token, CancellationToken cancellationToken);

    Task<AzureDevOpsResult<IReadOnlyList<AzureDevOpsProject>>> ListProjectsAsync(
        string organizationUrl, string token, CancellationToken cancellationToken);

    /// <summary>The project's enabled work item types with their states.</summary>
    Task<AzureDevOpsResult<IReadOnlyList<AzureDevOpsWorkItemType>>> ListWorkItemTypesAsync(
        string organizationUrl, string token, Guid projectId, CancellationToken cancellationToken);

    Task<AzureDevOpsResult<AzureDevOpsWorkItem>> CreateWorkItemAsync(
        string organizationUrl, string token, Guid projectId, string workItemType, AzureDevOpsWorkItemFields fields,
        CancellationToken cancellationToken);

    Task<AzureDevOpsResult<AzureDevOpsWorkItem>> UpdateWorkItemAsync(
        string organizationUrl, string token, int workItemId, AzureDevOpsWorkItemFields fields,
        CancellationToken cancellationToken);

    /// <summary>Numbers of the project's work items changed at or after <paramref name="changedSince"/> (WIQL).</summary>
    Task<AzureDevOpsResult<IReadOnlyList<int>>> QueryChangedWorkItemsAsync(
        string organizationUrl, string token, Guid projectId, DateTime changedSince, CancellationToken cancellationToken);

    /// <summary>The fields Specta pulls, for at most 200 items; items that no longer exist are left out.</summary>
    Task<AzureDevOpsResult<IReadOnlyList<AzureDevOpsWorkItemSnapshot>>> GetWorkItemsAsync(
        string organizationUrl, string token, IReadOnlyCollection<int> workItemIds, CancellationToken cancellationToken);
}
