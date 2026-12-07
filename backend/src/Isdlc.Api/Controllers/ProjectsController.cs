using Isdlc.Api.Common;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Projects;
using Isdlc.Application.Projects.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>Requests and projects: /api/v1/projects. Contract: docs/projects-api.md</summary>
public class ProjectsController(
    IProjectService projectService, IProjectSummaryService summaryService, IProjectStatusService statusService)
    : ApiControllerBase
{
    /// <summary>
    /// Filters: ?status=UnderReview&amp;status=Active&amp;search=portal&amp;personId=1. Paging: ?page=1&amp;pageSize=20.
    /// One list for requests and projects (karar 17): the Talepler tab is status=UnderReview.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<ProjectListItemDto>>(StatusCodes.Status200OK)]
    public async Task<PagedResult<ProjectListItemDto>> List(
        [FromQuery] ProjectFilter filter, [FromQuery] PageRequest pageRequest, CancellationToken cancellationToken)
    {
        return await projectService.ListAsync(filter, pageRequest, cancellationToken);
    }

    /// <summary>The overview on top of the project's "Genel Bilgiler" tab (Faz 5 · F1).</summary>
    [HttpGet("{projectId:int}/summary")]
    [ProducesResponseType<ProjectSummaryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ProjectSummaryDto> GetSummary(int projectId, CancellationToken cancellationToken)
    {
        return await summaryService.GetAsync(projectId, cancellationToken);
    }

    [HttpGet("{projectId:int}")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ProjectDto> Get(int projectId, CancellationToken cancellationToken)
    {
        return await projectService.GetAsync(projectId, cancellationToken);
    }

    /// <summary>
    /// A new request. It starts UnderReview (Değerlendirmede) and gets the next Proje No (e.g. 19); with templateId it
    /// also gets the template's milestones and work items. Needs the Analysis permission.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectDto>> Create(CreateProjectDto request, CancellationToken cancellationToken)
    {
        var created = await projectService.CreateAsync(request, cancellationToken);
        return Created($"/api/v1/projects/{created.Id}", created);
    }

    /// <summary>Updates the basic information of a project that takes records. The status is not changed here.</summary>
    [HttpPut("{projectId:int}")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ProjectDto> Update(int projectId, UpdateProjectDto request, CancellationToken cancellationToken)
    {
        return await projectService.UpdateAsync(projectId, request, cancellationToken);
    }

    /// <summary>
    /// Moves the project to another status (karar 17b). Closing and reopening need Project Management, leaving
    /// Rejected or Postponed needs Approval; Rejected and Postponed themselves are set by reject / postpone.
    /// </summary>
    [HttpPut("{projectId:int}/status")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ProjectDto> ChangeStatus(
        int projectId, ChangeProjectStatusDto request, CancellationToken cancellationToken)
    {
        return await statusService.ChangeStatusAsync(projectId, request, cancellationToken);
    }

    /// <summary>Rejects the project with the Talep Ret / Erteleme Formu (Approval).</summary>
    [HttpPost("{projectId:int}/reject")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ProjectDto> Reject(int projectId, RejectProjectDto request, CancellationToken cancellationToken)
    {
        return await statusService.RejectAsync(projectId, request, cancellationToken);
    }

    /// <summary>Postpones the project with the form and a re-evaluation date (Approval).</summary>
    [HttpPost("{projectId:int}/postpone")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ProjectDto> Postpone(int projectId, PostponeProjectDto request, CancellationToken cancellationToken)
    {
        return await statusService.PostponeAsync(projectId, request, cancellationToken);
    }

    /// <summary>Takes a postponed or rejected project back to a status that takes records (Approval).</summary>
    [HttpPost("{projectId:int}/resume")]
    [ProducesResponseType<ProjectDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ProjectDto> Resume(int projectId, ResumeProjectDto request, CancellationToken cancellationToken)
    {
        return await statusService.ResumeAsync(projectId, request, cancellationToken);
    }

    /// <summary>The project's filled-in Talep Ret / Erteleme Formları, newest first.</summary>
    [HttpGet("{projectId:int}/request-decisions")]
    [ProducesResponseType<IReadOnlyList<RequestDecisionDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IReadOnlyList<RequestDecisionDto>> GetRequestDecisions(
        int projectId, CancellationToken cancellationToken)
    {
        return await statusService.GetRequestDecisionsAsync(projectId, cancellationToken);
    }
}
