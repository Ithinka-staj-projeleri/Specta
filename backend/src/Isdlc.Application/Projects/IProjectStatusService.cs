using Isdlc.Application.Projects.Dtos;

namespace Isdlc.Application.Projects;

/// <summary>
/// A project's status (Faz 8, kararlar 17–17b): the status endpoint, the rejection / postponement decision and taking a
/// project back. Rules: ProjectStatusRules; contract: docs/work-items.md → 3.4, 4.7.
/// </summary>
public interface IProjectStatusService
{
    Task<ProjectDto> ChangeStatusAsync(int projectId, ChangeProjectStatusDto request, CancellationToken cancellationToken);

    Task<ProjectDto> RejectAsync(int projectId, RejectProjectDto request, CancellationToken cancellationToken);

    Task<ProjectDto> PostponeAsync(int projectId, PostponeProjectDto request, CancellationToken cancellationToken);

    Task<ProjectDto> ResumeAsync(int projectId, ResumeProjectDto request, CancellationToken cancellationToken);

    /// <summary>Every filled-in form of the project, newest first.</summary>
    Task<IReadOnlyList<RequestDecisionDto>> GetRequestDecisionsAsync(int projectId, CancellationToken cancellationToken);
}
