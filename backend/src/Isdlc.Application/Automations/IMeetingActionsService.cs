using Isdlc.Application.Automations.Dtos;

namespace Isdlc.Application.Automations;

/// <summary>The meeting automation's card (docs/automations.md → 4.2).</summary>
public interface IMeetingActionsService
{
    /// <summary>The card; null when there is nothing to show. 404 for unknown minutes.</summary>
    Task<MeetingActionsDto?> GetAsync(int projectId, int meetingId, CancellationToken cancellationToken);

    /// <summary>Saves one suggestion as an open issue of the minutes, as the signed-in person.</summary>
    Task<MeetingActionsDto?> AddItemAsync(int projectId, int meetingId, int index, CancellationToken cancellationToken);

    /// <summary>Leaves one suggestion out.</summary>
    Task<MeetingActionsDto?> DismissItemAsync(int projectId, int meetingId, int index, CancellationToken cancellationToken);

    /// <summary>Closes the card; the suggestions not added are left out.</summary>
    Task DismissAsync(int projectId, int meetingId, CancellationToken cancellationToken);

    /// <summary>A failed run starts again.</summary>
    Task<MeetingActionsDto?> RetryAsync(int projectId, int meetingId, CancellationToken cancellationToken);
}
