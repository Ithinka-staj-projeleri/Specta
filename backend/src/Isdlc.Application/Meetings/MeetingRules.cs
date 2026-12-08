using Isdlc.Application.Meetings.Dtos;
using Isdlc.Application.OpenIssues;
using Isdlc.Domain.Meetings;

namespace Isdlc.Application.Meetings;

/// <summary>
/// The minutes' participants (docs/open-issues-meetings-api.md → Faz 4 · E4).
/// Pure: no database, every case unit tested.
/// </summary>
public static class MeetingRules
{
    /// <summary>Trimmed, in the order entered; an empty role is no role. Names are required by the DTO.</summary>
    public static List<MeetingParticipant> ToParticipants(IEnumerable<MeetingParticipantDto> participants) =>
        participants
            .Select(p => new MeetingParticipant(p.Name!.Trim(), OpenIssueRules.Clean(p.Role)))
            .ToList();

    /// <summary>"Elif Yılmaz, Can Öztürk" for the list.</summary>
    public static string NamesOf(IEnumerable<MeetingParticipant> participants) =>
        string.Join(", ", participants.Select(p => p.Name));
}
