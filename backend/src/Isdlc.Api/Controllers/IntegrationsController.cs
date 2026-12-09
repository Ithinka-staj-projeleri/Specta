using Isdlc.Api.Common;
using Isdlc.Application.Integrations;
using Isdlc.Application.Integrations.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>
/// /api/v1/integrations — connections to outside systems (Faz 9). Today the company's Azure DevOps connection, for the
/// company administrator only. Contract: docs/azure-devops.md → 6.1.
/// </summary>
public class IntegrationsController(
    IAzureDevOpsConnectionService azureDevOps, IAzureDevOpsProjectService azureDevOpsProjects) : ApiControllerBase
{
    /// <summary>The organization's projects, for linking a Specta project. Needs Proje Yönetimi.</summary>
    [HttpGet("azure-devops/projects")]
    [ProducesResponseType<IReadOnlyList<AzureDevOpsProject>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IReadOnlyList<AzureDevOpsProject>> ListAzureDevOpsProjects(CancellationToken cancellationToken)
    {
        return await azureDevOpsProjects.ListAzureProjectsAsync(cancellationToken);
    }

    /// <summary>An Azure project's work item types and their states. Needs Proje Yönetimi.</summary>
    [HttpGet("azure-devops/projects/{azureProjectId:guid}/work-item-types")]
    [ProducesResponseType<IReadOnlyList<AzureDevOpsWorkItemType>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IReadOnlyList<AzureDevOpsWorkItemType>> ListAzureDevOpsWorkItemTypes(
        Guid azureProjectId, CancellationToken cancellationToken)
    {
        return await azureDevOpsProjects.ListWorkItemTypesAsync(azureProjectId, cancellationToken);
    }

    /// <summary>The company's Azure DevOps connection; "connected": false when there is none. The token is never returned.</summary>
    [HttpGet("azure-devops")]
    [ProducesResponseType<AzureDevOpsConnectionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<AzureDevOpsConnectionDto> GetAzureDevOps(CancellationToken cancellationToken)
    {
        return await azureDevOps.GetAsync(cancellationToken);
    }

    /// <summary>Saves the address, the token (empty keeps the saved one) and the switch; an active connection is checked first.</summary>
    [HttpPut("azure-devops")]
    [ProducesResponseType<AzureDevOpsConnectionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<AzureDevOpsConnectionDto> SaveAzureDevOps(
        SaveAzureDevOpsConnectionDto request, CancellationToken cancellationToken)
    {
        return await azureDevOps.SaveAsync(request, cancellationToken);
    }
}
