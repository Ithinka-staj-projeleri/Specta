using Isdlc.Application.Integrations.Dtos;

namespace Isdlc.Application.Integrations;

/// <summary>
/// Linking a project to an Azure DevOps project and sending its work items. Linking and the Azure lists need Proje
/// Yönetimi; reading, "Şimdi eşitle" and sending an item are everyone's. 400 when the company has no usable connection,
/// 503 when Azure does not answer. Contract: docs/azure-devops.md → 6.2, 6.3, 7.
/// </summary>
public interface IAzureDevOpsProjectService
{
    Task<IReadOnlyList<AzureDevOpsProject>> ListAzureProjectsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<AzureDevOpsWorkItemType>> ListWorkItemTypesAsync(Guid azureProjectId, CancellationToken cancellationToken);

    Task<AzureDevOpsProjectLinkDto> GetLinkAsync(int projectId, CancellationToken cancellationToken);

    /// <summary>Links (or re-links) the project. 409 when the project takes no records.</summary>
    Task<AzureDevOpsProjectLinkDto> SaveLinkAsync(
        int projectId, SaveAzureDevOpsProjectLinkDto request, CancellationToken cancellationToken);

    /// <summary>The project's items stop being sent (Paused); nothing is deleted in Azure.</summary>
    Task RemoveLinkAsync(int projectId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AzureDevOpsWorkItemLinkDto>> ListWorkItemLinksAsync(int projectId, CancellationToken cancellationToken);

    /// <summary>Sends the project's pending items now.</summary>
    Task<AzureDevOpsSyncResultDto> SyncAsync(int projectId, CancellationToken cancellationToken);

    /// <summary>Sends one item now: opens it in Azure if it is not there, or tries a failed one again.</summary>
    Task<AzureDevOpsWorkItemLinkDto> SendWorkItemAsync(int projectId, int workItemId, CancellationToken cancellationToken);
}
