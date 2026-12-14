using Isdlc.Domain.Automations;

namespace Isdlc.Application.Automations.Dtos;

/// <summary>GET /automations: the catalog with the company's switches. AiAvailable false: nothing runs whatever is on.</summary>
public record AutomationListDto(bool AiAvailable, string? AiUnavailableReason, bool CanEdit, IReadOnlyList<AutomationDto> Items);

/// <summary>One automation; the counts are for the current UTC month.</summary>
public record AutomationDto(
    AutomationKind Kind,
    string Name,
    string Description,
    string Trigger,
    IReadOnlyList<string> Does,
    IReadOnlyList<string> Never,
    bool IsEnabled,
    int MonthRunCount,
    long MonthTokens,
    DateTime? LastRunAt);

/// <summary>PUT /automations/{kind}.</summary>
public record SetAutomationDto
{
    public bool IsEnabled { get; init; }
}

/// <summary>One row of "Çalıştırmalar". Summary says what the assistant said, in a line.</summary>
public record AutomationRunDto(
    int Id,
    AutomationKind Kind,
    AutomationRunStatus Status,
    AutomationRecordDto Project,
    AutomationRecordDto? Meeting,
    string? Summary,
    string? LastError,
    AutomationRunResolution? Resolution,
    string? ModelName,
    DateTime CreatedAt,
    DateTime? CompletedAt);

public record AutomationRecordDto(int Id, string Code, string Name);

/// <summary>A pending run the background worker runs, as the user who created the record.</summary>
public record PendingAutomationRun(int Id, AutomationKind Kind, int ActAsUserId);
