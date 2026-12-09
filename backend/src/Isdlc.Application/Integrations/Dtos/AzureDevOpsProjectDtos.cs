using System.ComponentModel.DataAnnotations;
using Isdlc.Domain.Integrations;

namespace Isdlc.Application.Integrations.Dtos;

/// <summary>
/// GET /projects/{projectId}/azure-devops. Available is false when the company has no active connection: the screen then
/// shows nothing of Azure DevOps. The counts are the project's work item links by status.
/// </summary>
public record AzureDevOpsProjectLinkDto(
    bool Available,
    bool Linked,
    Guid? AzureProjectId,
    string? AzureProjectName,
    string? WorkItemType,
    string? AreaPath,
    int Pending,
    int Synced,
    int Failed,
    string? ConnectionError);

/// <summary>PUT /projects/{projectId}/azure-devops.</summary>
public class SaveAzureDevOpsProjectLinkDto
{
    [Required(ErrorMessage = "Azure DevOps projesi seçilmelidir.")]
    public Guid? AzureProjectId { get; set; }

    [Required(ErrorMessage = "İş türü seçilmelidir.")]
    [MaxLength(AzureDevOpsProjectLink.WorkItemTypeMaxLength)]
    public string? WorkItemType { get; set; }

    [MaxLength(AzureDevOpsProjectLink.AreaPathMaxLength)]
    public string? AreaPath { get; set; }

    /// <summary>Also send the project's work items that are not canceled and not in Azure yet.</summary>
    public bool SendExistingItems { get; set; }
}

/// <summary>A work item's counterpart in Azure (GET /projects/{projectId}/azure-devops/work-items and "Yeniden gönder").</summary>
public record AzureDevOpsWorkItemLinkDto(
    int WorkItemId,
    int? ExternalId,
    string? Url,
    string? ExternalState,
    AzureDevOpsSyncStatus Status,
    DateTime? LastSyncedAt,
    string? LastError);

/// <summary>POST /projects/{projectId}/azure-devops/sync. Pulled stays 0 until changes are read from Azure (I4).</summary>
public record AzureDevOpsSyncResultDto(int Pushed, int Pulled, int Failed);
