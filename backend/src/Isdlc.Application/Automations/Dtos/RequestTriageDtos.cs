using Isdlc.Domain.Automations;
using Isdlc.Domain.Projects;

namespace Isdlc.Application.Automations.Dtos;

/// <summary>
/// The "Ön değerlendirme" card on a request (GET /projects/{id}/triage). Pending: the assistant is still reading it;
/// Failed: LastError says why and "Tekrar dene" is possible while the request is under review.
/// </summary>
public record RequestTriageDto(
    int RunId,
    AutomationRunStatus Status,
    RequestTriageOutcome? Outcome,
    string? Message,
    RequestType? SuggestedType,
    AutomationRecordDto? DuplicateOf,
    string? LastError,
    bool CanRetry,
    DateTime CreatedAt,
    DateTime? CompletedAt);
