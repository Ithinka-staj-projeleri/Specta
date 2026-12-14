using Isdlc.Domain.Automations;
using Isdlc.Domain.OpenIssues;

namespace Isdlc.Application.Automations;

public enum MeetingActionState
{
    Pending,

    /// <summary>A person saved it as an open issue (OpenIssueId).</summary>
    Added,

    Dismissed,
}

/// <summary>
/// One suggestion as stored in AutomationRun.Result. An action's owner is a team member (OwnerUserId) or someone outside
/// the system (OwnerName), or nobody when the minutes name nobody; a decision has none (whoever adds it owns it).
/// </summary>
public class MeetingActionItem
{
    public int Index { get; set; }
    public OpenIssueType Type { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int? OwnerUserId { get; set; }
    public string? OwnerName { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? Evidence { get; set; }
    public List<string> Warnings { get; set; } = [];
    public MeetingActionState State { get; set; } = MeetingActionState.Pending;
    public int? OpenIssueId { get; set; }
}

/// <summary>What the meeting automation stores in AutomationRun.Result.</summary>
public class MeetingActionsResult
{
    public string? Summary { get; set; }
    public List<MeetingActionItem> Items { get; set; } = [];
}

/// <summary>Rules of "Tutanaktan karar ve aksiyon önerisi" (docs/automations.md → 4.2); pure, tested without a database.</summary>
public static class MeetingActionsRules
{
    /// <summary>Suggestions kept from one run; the rest are dropped.</summary>
    public const int MaxItems = 20;

    // The open issue's own limits (OpenIssueConfiguration).
    public const int MaxTitleLength = 300;
    public const int MaxDescriptionLength = 2000;
    public const int MaxOwnerNameLength = 200;

    /// <summary>The text the agent reads: the agenda, the summary and the next steps, under Turkish headings.</summary>
    public static string NotesOf(string agenda, string? summary, string? nextSteps)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(agenda))
        {
            parts.Add($"Gündem:\n{agenda.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(summary))
        {
            parts.Add($"Özet / notlar:\n{summary.Trim()}");
        }

        if (!string.IsNullOrWhiteSpace(nextSteps))
        {
            parts.Add($"Sonraki adımlar:\n{nextSteps.Trim()}");
        }

        return string.Join("\n\n", parts);
    }

    /// <summary>The card is shown while nobody closed it and something is left to decide or to retry.</summary>
    public static bool IsShown(AutomationRun run, MeetingActionsResult? result) =>
        run.Resolution is null
        && (run.Status != AutomationRunStatus.Done
            || (result is not null && result.Items.Any(i => i.State == MeetingActionState.Pending)));

    /// <summary>A line for the runs list.</summary>
    public static string Summary(MeetingActionsResult result)
    {
        if (result.Items.Count == 0)
        {
            return "Öneri yok";
        }

        var added = result.Items.Count(i => i.State == MeetingActionState.Added);
        return added == 0 ? $"{result.Items.Count} öneri" : $"{result.Items.Count} öneri, {added} tanesi eklendi";
    }
}
