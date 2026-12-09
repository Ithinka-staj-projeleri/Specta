using Isdlc.Application.Common.Models;
using Isdlc.Application.OpenIssues.Dtos;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Requirements;
using Isdlc.Domain.Risks;
using Isdlc.Domain.WorkItems;

namespace Isdlc.Application.Dashboard.Dtos;

/// <summary>Which projects the general sections count: all of them, or only the user's (ProjectPeople.WorksOn).</summary>
public enum DashboardScope
{
    All,
    Mine,
}

/// <summary>GET /api/v1/dashboard. Contract: docs/dashboard-api.md; Faz 8 changes: docs/work-items.md → 9.</summary>
public record DashboardDto(
    DashboardScope Scope,
    DashboardSummaryDto Summary,
    IReadOnlyList<ProjectStatusCountDto> Statuses, // every status, empty ones too, in the list's order
    WorkItemCategoryCountsDto WorkItems,           // work items of the open projects, by category
    DashboardListDto<DashboardWorkItemDto> MyWorkItems,
    DashboardListDto<DashboardOpenIssueDto> MyOpenIssues,
    DashboardListDto<DashboardOpenIssueDto> MyOpenIssuesDueThisWeek, // F2: mine, not closed, due from today to Sunday
    DashboardListDto<DashboardOpenIssueDto> OverdueOpenIssues,
    IReadOnlyList<RecentActivityDto> RecentActivity,
    DashboardListDto<HighRiskDto> HighRisks,
    IReadOnlyList<TeamMemberWorkloadDto> TeamWorkload, // F2: every active user, the busiest first
    DashboardListDto<UnplannedRequirementDto> UnplannedRequirements);

public record DashboardSummaryDto(
    int WaitingRequests, // Değerlendirmede
    int ActiveProjects,  // Planlandı and Devam Ediyor
    int MyOpenWorkItems, // work items the user is assigned to that are not finished
    int OverdueOpenIssues,
    int OverdueProjects,
    FinishedThisYearDto FinishedThisYear,
    int HighRisks,
    int UnplannedRequirements); // approved, on open projects, no work item that counts

/// <summary>Records that finished this year, by their final status.</summary>
public record FinishedThisYearDto(int Closed, int Rejected);

/// <summary>How many of the counted projects are in a status.</summary>
public record ProjectStatusCountDto(ProjectStatus Status, int Count);

/// <summary>Work items by status category (WorkItemRules.CategoryOf).</summary>
public record WorkItemCategoryCountsDto(int Waiting, int NotStarted, int Started, int Completed, int Canceled);

/// <summary>The first rows of a list (at most 10) and how many there are in total.</summary>
public record DashboardListDto<T>(int TotalCount, IReadOnlyList<T> Items);

public record DashboardProjectDto(int Id, string Code, string Name);

/// <summary>A work item the signed-in user is assigned to and that is not finished (Faz 8, replaces the waiting steps).</summary>
public record DashboardWorkItemDto(
    DashboardProjectDto Project,
    int Id,
    string Code,
    string Title,
    WorkItemStatus Status,
    WorkItemPriority Priority,
    DateOnly? DueDate,
    bool IsOverdue,
    bool IsBlocked); // waits for items that are not finished yet

public record DashboardOpenIssueDto(
    DashboardProjectDto Project,
    int Id,
    string Code,
    OpenIssueType Type,
    string Title,
    OwnerDto Owner,
    DateOnly? DueDate,
    OpenIssueStatus Status,
    bool IsOverdue);

/// <summary>
/// An approved requirement on an open project that is not turned into work yet (RequirementService.HasNoWorkItems):
/// Azure DevOps' "User Stories without child Tasks" query.
/// </summary>
public record UnplannedRequirementDto(
    DashboardProjectDto Project,
    int Id,
    string Code,
    string Title,
    RequirementPriority Priority);

/// <summary>A risk that is not closed and whose score is high (15 or more, RiskRules).</summary>
public record HighRiskDto(
    DashboardProjectDto Project,
    int Id,
    string Code,
    string Title,
    int Probability,
    int Impact,
    int Score,
    RiskStatus Status,
    UserSummaryDto Owner);

/// <summary>A work item that moved to another status, from the audit log (Faz 8, replaces the process records).</summary>
public record RecentActivityDto(
    DashboardProjectDto Project,
    int WorkItemId,
    string Code,
    string Title,
    WorkItemStatus Status, // the new status
    UserSummaryDto PerformedBy,
    DateTime PerformedAt);
