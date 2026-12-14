using Isdlc.Api.Common;
using Isdlc.Application.Automations;
using Isdlc.Application.Automations.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>
/// The assistant's suggestions on minutes: /api/v1/projects/{projectId}/meetings/{meetingId}/suggestions.
/// Contract: docs/automations.md → 4.2. A sub-resource, so the routes are written in full.
/// </summary>
public class MeetingSuggestionsController(IMeetingActionsService service) : ApiControllerBase
{
    private const string Route = "/api/v1/projects/{projectId:int}/meetings/{meetingId:int}/suggestions";

    /// <summary>The card; 204 when there is nothing to show.</summary>
    [HttpGet(Route)]
    [ProducesResponseType<MeetingActionsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(int projectId, int meetingId, CancellationToken cancellationToken)
    {
        var card = await service.GetAsync(projectId, meetingId, cancellationToken);
        return card is null ? NoContent() : Ok(card);
    }

    /// <summary>Saves one suggestion as an open issue of the minutes ("Ekle").</summary>
    [HttpPost(Route + "/items/{index:int}/add")]
    [ProducesResponseType<MeetingActionsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<MeetingActionsDto?> Add(int projectId, int meetingId, int index, CancellationToken cancellationToken)
    {
        return await service.AddItemAsync(projectId, meetingId, index, cancellationToken);
    }

    /// <summary>Leaves one suggestion out.</summary>
    [HttpPost(Route + "/items/{index:int}/dismiss")]
    [ProducesResponseType<MeetingActionsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<MeetingActionsDto?> DismissItem(
        int projectId, int meetingId, int index, CancellationToken cancellationToken)
    {
        return await service.DismissItemAsync(projectId, meetingId, index, cancellationToken);
    }

    /// <summary>Closes the card.</summary>
    [HttpPost(Route + "/dismiss")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Dismiss(int projectId, int meetingId, CancellationToken cancellationToken)
    {
        await service.DismissAsync(projectId, meetingId, cancellationToken);
        return NoContent();
    }

    /// <summary>A failed run starts again ("Tekrar dene").</summary>
    [HttpPost(Route + "/retry")]
    [ProducesResponseType<MeetingActionsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<MeetingActionsDto?> Retry(int projectId, int meetingId, CancellationToken cancellationToken)
    {
        return await service.RetryAsync(projectId, meetingId, cancellationToken);
    }
}
