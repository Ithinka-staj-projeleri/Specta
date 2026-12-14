using Isdlc.Api.Common;
using Isdlc.Application.Automations;
using Isdlc.Application.Automations.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>
/// A request's "Ön değerlendirme": /api/v1/projects/{projectId}/triage. Contract: docs/automations.md → 4.1.
/// It is a sub-resource of projects, so the routes are written in full ("/" ignores the base route).
/// </summary>
public class RequestTriagesController(IRequestTriageService service) : ApiControllerBase
{
    private const string Route = "/api/v1/projects/{projectId:int}/triage";

    /// <summary>The card; 204 when there is nothing to show.</summary>
    [HttpGet(Route)]
    [ProducesResponseType<RequestTriageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(int projectId, CancellationToken cancellationToken)
    {
        var triage = await service.GetAsync(projectId, cancellationToken);
        return triage is null ? NoContent() : Ok(triage);
    }

    /// <summary>Saves the suggested type on the request; the card closes.</summary>
    [HttpPost(Route + "/apply-type")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApplyType(int projectId, CancellationToken cancellationToken)
    {
        await service.ApplyTypeAsync(projectId, cancellationToken);
        return NoContent();
    }

    /// <summary>Closes the card; nothing on the request changes.</summary>
    [HttpPost(Route + "/dismiss")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Dismiss(int projectId, CancellationToken cancellationToken)
    {
        await service.DismissAsync(projectId, cancellationToken);
        return NoContent();
    }

    /// <summary>A failed triage starts again ("Tekrar dene").</summary>
    [HttpPost(Route + "/retry")]
    [ProducesResponseType<RequestTriageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<RequestTriageDto?> Retry(int projectId, CancellationToken cancellationToken)
    {
        return await service.RetryAsync(projectId, cancellationToken);
    }
}
