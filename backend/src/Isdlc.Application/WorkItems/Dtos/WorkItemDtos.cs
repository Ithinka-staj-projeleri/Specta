using System.ComponentModel.DataAnnotations;
using Isdlc.Application.Common.Models;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;

namespace Isdlc.Application.WorkItems.Dtos;

public record LabelSummaryDto(int Id, string Name, string Color);

/// <summary>The requirement a work item is done for (WorkItem.RequirementId).</summary>
public record WorkItemRequirementDto(int Id, string Code, string Title);

/// <summary>A work item named in another one's waiting links, or under the requirement it is done for.</summary>
public record WorkItemLinkDto(int Id, string Code, string Title, WorkItemStatus Status);

public record WorkItemListItemDto(
    int Id,
    string Code,
    string Title,
    WorkItemStatus Status,
    WorkItemPriority Priority,
    DateOnly? DueDate,
    int? MilestoneId,
    int SortOrder,
    bool RequiresApproval,
    bool IsBlocked,
    IReadOnlyList<UserSummaryDto> Assignees,
    IReadOnlyList<LabelSummaryDto> Labels,
    int AttachmentCount,
    WorkItemRequirementDto? Requirement)
{
    /// <summary>Derived from the status; never stored.</summary>
    public WorkItemStatusCategory StatusCategory => WorkItemRules.CategoryOf(Status);
}

public record WorkItemDto(
    int Id,
    int ProjectId,
    string Code,
    string Title,
    string? Description,
    WorkItemStatus Status,
    WorkItemPriority Priority,
    DateOnly? DueDate,
    int? MilestoneId,
    int SortOrder,
    bool RequiresApproval,
    bool IsBlocked,
    IReadOnlyList<UserSummaryDto> Assignees,
    IReadOnlyList<LabelSummaryDto> Labels,
    IReadOnlyList<WorkItemLinkDto> WaitsFor,
    IReadOnlyList<WorkItemLinkDto> WaitedBy,
    IReadOnlyList<AttachmentDto> Attachments,
    DateTime? CompletedAt,
    DateTime? CanceledAt,
    UserSummaryDto CreatedBy,
    DateTime CreatedAt,
    UserSummaryDto? UpdatedBy,
    DateTime? UpdatedAt,
    WorkItemRequirementDto? Requirement)
{
    /// <summary>Derived from the status; never stored.</summary>
    public WorkItemStatusCategory StatusCategory => WorkItemRules.CategoryOf(Status);
}

/// <summary>The project of a row in "Görevlerim".</summary>
public record MyWorkItemProjectDto(int Id, string Code, string Name, ProjectStatus Status);

/// <summary>A row of "Görevlerim" (GET /api/v1/my-work-items): a work item the signed-in user is assigned to, in any project.</summary>
public record MyWorkItemDto(
    MyWorkItemProjectDto Project,
    int Id,
    string Code,
    string Title,
    WorkItemStatus Status,
    WorkItemPriority Priority,
    DateOnly? DueDate,
    bool IsOverdue,
    bool IsBlocked,
    bool RequiresApproval,
    string? MilestoneName)
{
    /// <summary>Derived from the status; never stored.</summary>
    public WorkItemStatusCategory StatusCategory => WorkItemRules.CategoryOf(Status);
}

/// <summary>
/// "Görevlerim" filters, all optional: ?status=Todo&amp;status=InProgress&amp;overdue=true&amp;includeFinished=true&amp;q=depo.
/// By default only unfinished items on projects that take records; includeFinished adds finished items and closed projects.
/// q searches the item's code and title and the project's number and name.
/// </summary>
public record MyWorkItemFilter
{
    public WorkItemStatus[]? Status { get; init; }

    /// <summary>Only items whose due date has passed and that are not finished.</summary>
    public bool Overdue { get; init; }

    public bool IncludeFinished { get; init; }

    [MaxLength(100, ErrorMessage = "Arama metni en fazla 100 karakter olabilir.")]
    public string? Q { get; init; }
}

/// <summary>
/// List filters, all optional: ?status=Todo&amp;status=InProgress&amp;milestoneId=4&amp;labelId=3&amp;assigneeId=7&amp;requirementId=2&amp;q=GRV-01.
/// milestoneId=0 lists the items without a milestone, requirementId=0 the items without a requirement.
/// </summary>
public record WorkItemFilter
{
    public WorkItemStatus[]? Status { get; init; }
    public int? MilestoneId { get; init; }
    public int? LabelId { get; init; }
    public int? AssigneeId { get; init; }
    public int? RequirementId { get; init; }

    [MaxLength(100, ErrorMessage = "Arama metni en fazla 100 karakter olabilir.")]
    public string? Q { get; init; }
}

/// <summary>
/// POST .../work-items (a new item, always Backlog) and PUT .../work-items/{id} (the form). The form replaces the
/// assignees and labels with the given lists; the status is read only by the form and left unchanged when null.
/// </summary>
public record SaveWorkItemDto
{
    [Required(ErrorMessage = "Başlık zorunludur.")]
    [MaxLength(300, ErrorMessage = "Başlık en fazla 300 karakter olabilir.")]
    public string? Title { get; init; }

    [MaxLength(10000, ErrorMessage = "Açıklama en fazla 10000 karakter olabilir.")]
    public string? Description { get; init; }

    public int? MilestoneId { get; init; }

    /// <summary>A requirement of the same project, or null / 0 for none. A newly chosen one must not be cancelled.</summary>
    public int? RequirementId { get; init; }

    public WorkItemPriority? Priority { get; init; }

    public DateOnly? DueDate { get; init; }

    public List<int>? AssigneeIds { get; init; }

    public List<int>? LabelIds { get; init; }

    public bool RequiresApproval { get; init; }

    public WorkItemStatus? Status { get; init; }
}

/// <summary>
/// POST .../work-items/bulk (karar 7d). A field left out is not changed; milestoneId 0 takes the items out of their
/// milestone, requirementId 0 takes them off their requirement and clearDueDate removes the due date.
/// </summary>
public record BulkWorkItemsDto
{
    [Required(ErrorMessage = "En az bir görev seçilmelidir.")]
    [MinLength(1, ErrorMessage = "En az bir görev seçilmelidir.")]
    [MaxLength(WorkItemService.MaxBulkCount, ErrorMessage = "Tek seferde en fazla 100 görev değiştirilebilir.")]
    public List<int>? WorkItemIds { get; init; }

    public WorkItemStatus? Status { get; init; }
    public WorkItemPriority? Priority { get; init; }
    public int? MilestoneId { get; init; }

    /// <summary>A requirement of the same project that is not cancelled, or 0 for none.</summary>
    public int? RequirementId { get; init; }

    public DateOnly? DueDate { get; init; }
    public bool ClearDueDate { get; init; }

    public List<int>? AddAssigneeIds { get; init; }
    public List<int>? RemoveAssigneeIds { get; init; }
    public List<int>? AddLabelIds { get; init; }
    public List<int>? RemoveLabelIds { get; init; }
}

public record BulkSkippedDto(string Code, string Reason);

/// <summary>Codes of the items that were saved, and of those left unchanged with the reason.</summary>
public record BulkResultDto(IReadOnlyList<string> Updated, IReadOnlyList<BulkSkippedDto> Skipped);

/// <summary>PUT .../work-items/order — one group's items in their new order; milestoneId null or 0 is the group without one.</summary>
public record WorkItemOrderDto
{
    public int? MilestoneId { get; init; }

    [Required(ErrorMessage = "Görevler gönderilmelidir.")]
    [MinLength(1, ErrorMessage = "Görevler gönderilmelidir.")]
    public List<int>? WorkItemIds { get; init; }
}

public record AddWaitsForDto
{
    [Required(ErrorMessage = "Beklenen görev seçilmelidir.")]
    public int? WaitsForId { get; init; }
}
