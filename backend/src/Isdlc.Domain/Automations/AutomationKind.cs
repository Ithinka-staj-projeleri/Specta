namespace Isdlc.Domain.Automations;

/// <summary>
/// The automations Specta offers (docs/automations.md). A fixed catalog: the company switches each on or off, it does not
/// write their instructions.
/// </summary>
public enum AutomationKind
{
    /// <summary>A new request is read when it is opened: ready, one thing missing, or a duplicate.</summary>
    RequestTriage,

    /// <summary>Minutes saved without open issues: the assistant suggests the decisions and actions in them.</summary>
    MeetingActions,
}

public enum AutomationRunStatus
{
    Pending,
    Done,
    Failed,
}

/// <summary>A person closed the run's card; it is no longer shown.</summary>
public enum AutomationRunResolution
{
    /// <summary>The suggestion was applied (e.g. the request's type).</summary>
    Applied,

    Dismissed,
}
