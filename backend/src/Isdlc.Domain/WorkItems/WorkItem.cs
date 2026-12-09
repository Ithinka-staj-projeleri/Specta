using Isdlc.Domain.Common;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Requirements;

namespace Isdlc.Domain.WorkItems;

/// <summary>
/// Görev: a piece of work in a project (Faz 8). Never deleted; canceled or marked duplicate instead (karar 8).
/// Contract: docs/work-items.md → WorkItem; rules: WorkItemRules.
/// </summary>
public class WorkItem : AuditableEntity, IAudited, IProjectRecord, ITenantOwned
{
    public int Id { get; set; }

    public int TenantId { get; set; }

    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;

    /// <summary>A milestone of the same project, or none.</summary>
    public int? MilestoneId { get; set; }
    public Milestone? Milestone { get; set; }

    /// <summary>
    /// The requirement the item is done for (Azure DevOps: the User Story a Task is a child of), or none. A requirement of
    /// the same project; at most one per item.
    /// </summary>
    public int? RequirementId { get; set; }
    public Requirement? Requirement { get; set; }

    /// <summary>"GRV-001", increasing within the project.</summary>
    public string Code { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    /// <summary>Plain text; line breaks are kept.</summary>
    public string? Description { get; set; }

    public WorkItemStatus Status { get; set; } = WorkItemStatus.Backlog;

    public WorkItemPriority Priority { get; set; } = WorkItemPriority.None;

    public DateOnly? DueDate { get; set; }

    /// <summary>"Onay gerekir": only a user with the approval permission moves it to Done (karar 21).</summary>
    public bool RequiresApproval { get; set; }

    /// <summary>Order within its group (its milestone, or the items without one).</summary>
    public int SortOrder { get; set; }

    /// <summary>Set by WorkItemRules.TimestampsAfter; never written by hand.</summary>
    public DateTime? CompletedAt { get; set; }
    public DateTime? CanceledAt { get; set; }

    public List<WorkItemAssignee> Assignees { get; set; } = [];
    public List<WorkItemLabel> Labels { get; set; } = [];

    /// <summary>The items this one waits for.</summary>
    public List<WorkItemDependency> WaitsFor { get; set; } = [];

    /// <summary>The items that wait for this one.</summary>
    public List<WorkItemDependency> WaitedBy { get; set; } = [];

    /// <summary>The files added to the item, removed ones included (they are only marked).</summary>
    public List<Attachment> Attachments { get; set; } = [];
}
