using Isdlc.Api.Common;
using Isdlc.Application.Integrations;
using Isdlc.Application.Integrations.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>
/// A project's Azure DevOps link: /api/v1/projects/{projectId}/azure-devops. Contract: docs/azure-devops.md → 6.2, 6.3.
/// It is a sub-resource of projects, so the routes are written in full ("/" ignores the base route).
/// </summary>
public class ProjectAzureDevOpsController(IAzureDevOpsProjectService service) : ApiControllerBase
{
    private const string Route = "/api/v1/projects/{projectId:int}/azure-devops";

    /// <summary>The link and its counts; "available": false when the company has no active connection.</summary>
    [HttpGet(Route)]
    [ProducesResponseType<AzureDevOpsProjectLinkDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<AzureDevOpsProjectLinkDto> Get(int projectId, CancellationToken cancellationToken)
    {
        return await service.GetLinkAsync(projectId, cancellationToken);
    }

    /// <summary>Links the project (Proje Yönetimi); with sendExistingItems its open work items are sent too.</summary>
    [HttpPut(Route)]
    [ProducesResponseType<AzureDevOpsProjectLinkDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<AzureDevOpsProjectLinkDto> Save(
        int projectId, SaveAzureDevOpsProjectLinkDto request, CancellationToken cancellationToken)
    {
        return await service.SaveLinkAsync(projectId, request, cancellationToken);
    }

    /// <summary>Removes the link (Proje Yönetimi); nothing is deleted in Azure.</summary>
    [HttpPost(Route + "/remove")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Remove(int projectId, CancellationToken cancellationToken)
    {
        await service.RemoveLinkAsync(projectId, cancellationToken);
        return NoContent();
    }

    /// <summary>Every work item's counterpart in Azure, by work item id; the screen puts them on the list and the detail.</summary>
    [HttpGet(Route + "/work-items")]
    [ProducesResponseType<IReadOnlyList<AzureDevOpsWorkItemLinkDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<AzureDevOpsWorkItemLinkDto>> ListWorkItems(int projectId, CancellationToken cancellationToken)
    {
        return await service.ListWorkItemLinksAsync(projectId, cancellationToken);
    }

    /// <summary>"Şimdi eşitle": sends the project's pending work items now.</summary>
    [HttpPost(Route + "/sync")]
    [ProducesResponseType<AzureDevOpsSyncResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<AzureDevOpsSyncResultDto> Sync(int projectId, CancellationToken cancellationToken)
    {
        return await service.SyncAsync(projectId, cancellationToken);
    }

    /// <summary>Sends one work item now: opens it in Azure, or tries a failed one again.</summary>
    [HttpPost("/api/v1/projects/{projectId:int}/work-items/{workItemId:int}/azure-devops")]
    [ProducesResponseType<AzureDevOpsWorkItemLinkDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<AzureDevOpsWorkItemLinkDto> SendWorkItem(
        int projectId, int workItemId, CancellationToken cancellationToken)
    {
        return await service.SendWorkItemAsync(projectId, workItemId, cancellationToken);
    }
}
