using Isdlc.Domain.Common;
using Isdlc.Domain.Meetings;
using Isdlc.Domain.Projects;

namespace Isdlc.Domain.Automations;

/// <summary>
/// One run of an automation on one record: a request (ProjectId) or minutes (MeetingId). Written by the background worker,
/// as the user who created the record. What the assistant suggested is in Result (JSON, its shape depends on Kind); the
/// assistant changes nothing, a person applies the suggestions from the record's card. One run per kind and record.
/// Not audited: the records people create from it are. Contract: docs/automations.md.
/// </summary>
public class AutomationRun : ITenantOwned
{
    public const int MaxErrorLength = 500;
    public const int MaxModelLength = 100;

    public int Id { get; set; }

    public int TenantId { get; set; }

    public AutomationKind Kind { get; set; }

    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    /// <summary>The minutes the run is about (MeetingActions); empty for a request.</summary>
    public int? MeetingId { get; set; }
    public Meeting? Meeting { get; set; }

    public AutomationRunStatus Status { get; set; } = AutomationRunStatus.Pending;

    /// <summary>Calls made so far; after AutomationRules.MaxAttempts failed ones the run is Failed.</summary>
    public int Attempts { get; set; }

    /// <summary>What the assistant suggested, as JSON; empty until the run is done.</summary>
    public string? Result { get; set; }

    /// <summary>Why the last call failed, for the screen (Turkish).</summary>
    public string? LastError { get; set; }

    public string? ModelName { get; set; }

    public AutomationRunResolution? Resolution { get; set; }
    public int? ResolvedById { get; set; }
    public DateTime? ResolvedAt { get; set; }

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>UTC; when the run was done or failed for good.</summary>
    public DateTime? CompletedAt { get; set; }

    /// <summary>Two people acting on the same card at once: the second gets 409.</summary>
    public byte[] RowVersion { get; set; } = [];
}
