using Isdlc.Domain.Automations;
using Isdlc.Domain.OpenIssues;

namespace Isdlc.Application.Automations.Dtos;

/// <summary>
/// "Asistanın önerileri" on minutes (GET /projects/{projectId}/meetings/{meetingId}/suggestions). Pending: the assistant is
/// still reading them; Failed: LastError says why.
/// </summary>
public record MeetingActionsDto(
    int RunId,
    AutomationRunStatus Status,
    string? Summary,
    IReadOnlyList<MeetingActionItemDto> Items,
    string? LastError,
    bool CanRetry,
    DateTime CreatedAt,
    DateTime? CompletedAt);

/// <summary>One suggestion; Owner is null when the minutes name nobody (or for a decision).</summary>
public record MeetingActionItemDto(
    int Index,
    OpenIssueType Type,
    string Title,
    string? Description,
    MeetingActionOwnerDto? Owner,
    DateOnly? DueDate,
    string? Evidence,
    IReadOnlyList<string> Warnings,
    MeetingActionState State,
    MeetingActionIssueDto? OpenIssue);

public record MeetingActionOwnerDto(int? UserId, string Name);

public record MeetingActionIssueDto(int Id, string Code);
