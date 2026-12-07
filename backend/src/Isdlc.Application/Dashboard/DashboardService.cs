using Isdlc.Application.Assessment;
using Isdlc.Application.Audit;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Dashboard.Dtos;
using Isdlc.Application.OpenIssues.Dtos;
using Isdlc.Application.Projects;
using Isdlc.Application.QuestionBank;
using Isdlc.Application.Risks;
using Isdlc.Application.WorkItems;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Risks;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Dashboard;

/// <summary>
/// The dashboard (docs/dashboard-api.md). Faz 8: the flow is gone, so the sections count statuses and work items
/// instead of steps and stages (docs/work-items.md → 9). "Open" projects are the ones that take records.
/// </summary>
public class DashboardService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    TimeProvider timeProvider,
    ITeamWorkloadService teamWorkload) : IDashboardService
{
    /// <summary>Each list shows its first rows; the rest is on the module's own page.</summary>
    public const int ListSize = 10;

    private const string WorkItemEntity = "WorkItem";
    private const string StatusField = "Status";

    private static readonly ProjectStatus[] OpenStatuses = ProjectStatusRules.OpenStatuses;
    private static readonly ProjectStatus[] FinishedStatuses = ProjectStatusRules.FinishedStatuses;
    private static readonly ProjectStatus[] AcceptedStatuses = [ProjectStatus.Planned, ProjectStatus.Active];
    private static readonly WorkItemStatus[] FinishedItems = [WorkItemStatus.Done, WorkItemStatus.Canceled, WorkItemStatus.Duplicate];

    public async Task<DashboardDto> GetAsync(DashboardScope scope, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId
            ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");
        if (!await dbContext.Users.AnyAsync(u => u.Id == userId, cancellationToken))
        {
            throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now);
        var endOfWeek = TeamWorkloadRules.EndOfWeek(today);

        // The general sections count requests and projects only (not improvement proposals).
        var projects = dbContext.Projects.AsNoTracking().Where(p => p.Kind == ProjectKind.Request);
        if (scope == DashboardScope.Mine)
        {
            // The projects the user works on (docs/dashboard-api.md, decision 4): as owner, or with a work item or an open
            // issue of theirs, so someone with no permission (a marketer with one task) has one too.
            projects = projects.Where(ProjectPeople.WorksOn(dbContext, userId));
        }

        var myWorkItems = await MyWorkItemsAsync(dbContext, userId, today, cancellationToken);
        var overdueOpenIssues = await OpenIssueListAsync(
            dbContext.OpenIssues.Where(x =>
                projects.Any(p => p.Id == x.ProjectId && OpenStatuses.Contains(p.Status))
                && x.Status != OpenIssueStatus.Closed && x.DueDate != null && x.DueDate < today),
            today, cancellationToken);
        var highRisks = await HighRisksAsync(projects, cancellationToken);

        var summary = new DashboardSummaryDto(
            WaitingRequests: await projects.CountAsync(p => p.Status == ProjectStatus.UnderReview, cancellationToken),
            ActiveProjects: await projects.CountAsync(p => AcceptedStatuses.Contains(p.Status), cancellationToken),
            MyOpenWorkItems: myWorkItems.TotalCount,
            OverdueOpenIssues: overdueOpenIssues.TotalCount,
            OverdueProjects: await projects.CountAsync(p => OpenStatuses.Contains(p.Status)
                && p.DueDate != null && p.DueDate < today, cancellationToken),
            FinishedThisYear: await FinishedThisYearAsync(projects, now, cancellationToken),
            HighRisks: highRisks.TotalCount);

        return new DashboardDto(
            scope,
            summary,
            await StatusesAsync(projects, cancellationToken),
            await WorkItemCountsAsync(projects, cancellationToken),
            myWorkItems,
            await OpenIssueListAsync(
                dbContext.OpenIssues.Where(x => x.OwnerUserId == userId && x.Status != OpenIssueStatus.Closed
                    && OpenStatuses.Contains(x.Project.Status)),
                today, cancellationToken),
            await OpenIssueListAsync(
                dbContext.OpenIssues.Where(x => x.OwnerUserId == userId && x.Status != OpenIssueStatus.Closed
                    && OpenStatuses.Contains(x.Project.Status)
                    && x.DueDate != null && x.DueDate >= today && x.DueDate <= endOfWeek),
                today, cancellationToken),
            overdueOpenIssues,
            await RecentActivityAsync(projects, cancellationToken),
            highRisks,
            await LevelsAsync(projects, cancellationToken),
            await AcceptanceQueueAsync(projects, cancellationToken),
            // The whole team, whatever the scope: the load of a person does not depend on whose projects are shown.
            await teamWorkload.GetAsync(cancellationToken));
    }

    /// <summary>
    /// Risks that are not closed and whose score is high, on open projects (docs/dashboard-api.md, decisions 10–11).
    /// The threshold comes from RiskRules, so the dashboard and the Risks tab always agree. Highest score first.
    /// </summary>
    private async Task<DashboardListDto<HighRiskDto>> HighRisksAsync(
        IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        var highMin = RiskRules.ScoreRange(RiskSeverity.High).Min;

        var risks = dbContext.Risks
            .AsNoTracking()
            .Where(r => projects.Any(p => p.Id == r.ProjectId && OpenStatuses.Contains(p.Status))
                && r.Status != RiskStatus.Closed
                && r.Probability * r.Impact >= highMin);

        var totalCount = await risks.CountAsync(cancellationToken);
        var items = await risks
            .OrderByDescending(r => r.Probability * r.Impact)
            // Proje No is a plain number kept as text: shorter first, so 9 comes before 14.
            .ThenBy(r => r.Project.Code.Length)
            .ThenBy(r => r.Project.Code)
            .ThenBy(r => r.Code.Length)
            .ThenBy(r => r.Code)
            .Take(ListSize)
            .Select(r => new HighRiskDto(
                new DashboardProjectDto(r.Project.Id, r.Project.Code, r.Project.Name),
                r.Id,
                r.Code,
                r.Title,
                r.Probability,
                r.Impact,
                r.Probability * r.Impact,
                r.Status,
                new UserSummaryDto(r.OwnerUser.Id, r.OwnerUser.FullName)))
            .ToListAsync(cancellationToken);

        return new DashboardListDto<HighRiskDto>(totalCount, items);
    }

    /// <summary>Open records by applied level; a record without a level is "not set" (decision 12).</summary>
    private static async Task<LevelCountsDto> LevelsAsync(IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        var counts = await projects
            .Where(p => OpenStatuses.Contains(p.Status))
            .GroupBy(p => p.Level)
            .Select(g => new { Level = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int CountOf(int? level) => counts.SingleOrDefault(c => c.Level == level)?.Count ?? 0;

        // A level outside 1–3 cannot be applied (Assessment); if one ever appears it is not counted as "not set".
        return new LevelCountsDto(CountOf(1), CountOf(2), CountOf(3), CountOf(null));
    }

    /// <summary>
    /// External requests under review with their customer fit survey (decision 13, docs/assessment-api.md → Gösterge
    /// paneli). The rating comes from CustomerFitRules and the form's bands, so it matches the Seviye &amp; Uygunluk tab.
    /// Longest waiting (oldest) first. Empty when the company has no customer fit survey.
    /// </summary>
    private async Task<DashboardListDto<AcceptanceQueueItemDto>> AcceptanceQueueAsync(
        IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        var survey = await dbContext.QuestionSets
            .AsNoTracking()
            .Where(s => s.Code == CustomerFitRules.SetCode)
            .Select(s => new { s.Id, s.Bands })
            .SingleOrDefaultAsync(cancellationToken);
        if (survey is null)
        {
            return new DashboardListDto<AcceptanceQueueItemDto>(0, []);
        }

        var requests = projects.Where(p => p.Status == ProjectStatus.UnderReview
            && p.Source == RequestSource.External && p.ParentProjectId == null);
        var totalCount = await requests.CountAsync(cancellationToken);

        var listed = await dbContext.Questions
            .Where(q => q.QuestionSetId == survey.Id)
            .Where(QuestionnaireRules.ListedIn(RequestSource.External))
            .CountAsync(cancellationToken);
        var bands = ScoreBands.Parse(survey.Bands);

        var rows = await requests
            .OrderBy(p => p.CreatedAt)
            // Proje No is a plain number kept as text: shorter first, so 9 comes before 14.
            .ThenBy(p => p.Code.Length)
            .ThenBy(p => p.Code)
            .Take(ListSize)
            .Select(p => new
            {
                Project = new DashboardProjectDto(p.Id, p.Code, p.Name),
                p.CreatedAt,
                // Answered questions of the survey and the points of their chosen options.
                Points = dbContext.QuestionAnswers
                    .Where(a => a.ProjectId == p.Id && a.Questionnaire.QuestionSetId == survey.Id && a.Option != null)
                    .Where(a => a.Question.IsActive && a.Question.Subcategory == RequestSource.External)
                    .Select(a => a.Option!.Points ?? 0)
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(x =>
        {
            var score = x.Points.Sum();
            var rating = listed > 0 && x.Points.Count == listed ? CustomerFitRules.RatingOf(bands, score) : null;
            return new AcceptanceQueueItemDto(x.Project, score, rating, x.Points.Count, listed, x.CreatedAt);
        }).ToList();

        return new DashboardListDto<AcceptanceQueueItemDto>(totalCount, items);
    }

    /// <summary>
    /// Work items the user is assigned to that are not finished, on open projects. Overdue first, then by due date
    /// (none last), then by project and code. Also the person profile's list (docs/users-api.md).
    /// </summary>
    internal static async Task<DashboardListDto<DashboardWorkItemDto>> MyWorkItemsAsync(
        IApplicationDbContext dbContext, int userId, DateOnly today, CancellationToken cancellationToken)
    {
        var items = dbContext.WorkItems
            .AsNoTracking()
            .Where(w => w.Assignees.Any(a => a.UserId == userId)
                && !FinishedItems.Contains(w.Status)
                && OpenStatuses.Contains(w.Project.Status));

        var totalCount = await items.CountAsync(cancellationToken);
        var rows = await items
            .OrderBy(w => w.DueDate != null && w.DueDate < today ? 0 : 1)
            .ThenBy(w => w.DueDate == null ? 1 : 0)
            .ThenBy(w => w.DueDate)
            .ThenBy(w => w.Project.Code.Length)
            .ThenBy(w => w.Project.Code)
            .ThenBy(w => w.Code.Length)
            .ThenBy(w => w.Code)
            .Take(ListSize)
            .Select(w => new DashboardWorkItemDto(
                new DashboardProjectDto(w.Project.Id, w.Project.Code, w.Project.Name),
                w.Id,
                w.Code,
                w.Title,
                w.Status,
                w.Priority,
                w.DueDate,
                w.DueDate != null && w.DueDate < today,
                w.WaitsFor.Any(d => !FinishedItems.Contains(d.WaitsFor.Status))))
            .ToListAsync(cancellationToken);

        return new DashboardListDto<DashboardWorkItemDto>(totalCount, rows);
    }

    /// <summary>Overdue first, then by due date (none last), then by code. Also the person profile's list (docs/users-api.md, P5).</summary>
    internal static async Task<DashboardListDto<DashboardOpenIssueDto>> OpenIssueListAsync(
        IQueryable<OpenIssue> issues, DateOnly today, CancellationToken cancellationToken)
    {
        var totalCount = await issues.CountAsync(cancellationToken);
        var items = await issues
            .AsNoTracking()
            .OrderBy(x => x.DueDate != null && x.DueDate < today ? 0 : 1)
            .ThenBy(x => x.DueDate == null ? 1 : 0)
            .ThenBy(x => x.DueDate)
            // Proje No is a plain number kept as text: shorter first, so 9 comes before 14.
            .ThenBy(x => x.Project.Code.Length)
            .ThenBy(x => x.Project.Code)
            .ThenBy(x => x.Code.Length)
            .ThenBy(x => x.Code)
            .Take(ListSize)
            .Select(x => new DashboardOpenIssueDto(
                new DashboardProjectDto(x.Project.Id, x.Project.Code, x.Project.Name),
                x.Id,
                x.Code,
                x.Type,
                x.Title,
                new OwnerDto(x.OwnerUserId, x.OwnerUser != null ? x.OwnerUser.FullName : x.OwnerName!),
                x.DueDate,
                x.Status,
                x.Status != OpenIssueStatus.Closed && x.DueDate != null && x.DueDate < today))
            .ToListAsync(cancellationToken);

        return new DashboardListDto<DashboardOpenIssueDto>(totalCount, items);
    }

    /// <summary>
    /// Records that finished this year (Tamamlandı, Kaybedildi, Reddedildi, Yönlendirildi). A project has no closing
    /// date of its own: its last change is used (docs/dashboard-api.md, decision 5).
    /// </summary>
    private static async Task<FinishedThisYearDto> FinishedThisYearAsync(
        IQueryable<Project> projects, DateTime now, CancellationToken cancellationToken)
    {
        var yearStart = new DateTime(now.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        var counts = await projects
            .Where(p => FinishedStatuses.Contains(p.Status) && (p.UpdatedAt ?? p.CreatedAt) >= yearStart)
            .GroupBy(p => p.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);

        return new FinishedThisYearDto(
            counts.GetValueOrDefault(ProjectStatus.Closed),
            counts.GetValueOrDefault(ProjectStatus.Lost),
            counts.GetValueOrDefault(ProjectStatus.Rejected),
            counts.GetValueOrDefault(ProjectStatus.Redirected));
    }

    /// <summary>The counted projects by status; every status, empty ones too, in the order of the enum.</summary>
    private static async Task<IReadOnlyList<ProjectStatusCountDto>> StatusesAsync(
        IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        var counts = await projects
            .GroupBy(p => p.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);

        return Enum.GetValues<ProjectStatus>()
            .OrderBy(s => ProjectStatusRules.CategoryOf(s))
            .Select(s => new ProjectStatusCountDto(s, counts.GetValueOrDefault(s)))
            .ToList();
    }

    /// <summary>The work items of the counted open projects, by status category.</summary>
    private async Task<WorkItemCategoryCountsDto> WorkItemCountsAsync(
        IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        var counts = await dbContext.WorkItems
            .AsNoTracking()
            .Where(w => projects.Any(p => p.Id == w.ProjectId && OpenStatuses.Contains(p.Status)))
            .GroupBy(w => w.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int CountOf(WorkItemStatusCategory category) =>
            counts.Where(c => WorkItemRules.CategoryOf(c.Status) == category).Sum(c => c.Count);

        return new WorkItemCategoryCountsDto(
            CountOf(WorkItemStatusCategory.Waiting),
            CountOf(WorkItemStatusCategory.NotStarted),
            CountOf(WorkItemStatusCategory.Started),
            CountOf(WorkItemStatusCategory.Completed),
            CountOf(WorkItemStatusCategory.Canceled));
    }

    /// <summary>
    /// The latest work item status changes on the counted projects, newest first, from the audit log. A few more rows
    /// than shown are read, since a row may change other fields too and is then checked in memory.
    /// </summary>
    private async Task<IReadOnlyList<RecentActivityDto>> RecentActivityAsync(
        IQueryable<Project> projects, CancellationToken cancellationToken)
    {
        var logs = await dbContext.AuditLogs
            .AsNoTracking()
            .Where(a => a.EntityName == WorkItemEntity
                && a.Changes.Contains("\"" + StatusField + "\"")
                && projects.Any(p => p.Id == a.ProjectId))
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .Take(ListSize * 3)
            .Select(a => new
            {
                a.EntityId,
                a.Changes,
                PerformedBy = new UserSummaryDto(a.User.Id, a.User.FullName),
                a.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        var changes = logs
            .Select(log => (Log: log, Status: AuditChangeReader.Read(log.Changes).FirstOrDefault(f => f.Name == StatusField)))
            .Where(c => c.Status is { Old: not null, New: not null } && c.Status.Old != c.Status.New
                && Enum.TryParse<WorkItemStatus>(c.Status.New, out _))
            .Take(ListSize)
            .ToList();
        if (changes.Count == 0)
        {
            return [];
        }

        var ids = changes.Select(c => c.Log.EntityId).Distinct().ToList();
        var items = await dbContext.WorkItems
            .AsNoTracking()
            .Where(w => ids.Contains(w.Id))
            .Select(w => new
            {
                w.Id, w.Code, w.Title, Project = new DashboardProjectDto(w.Project.Id, w.Project.Code, w.Project.Name),
            })
            .ToDictionaryAsync(w => w.Id, cancellationToken);

        return changes
            .Where(c => items.ContainsKey(c.Log.EntityId))
            .Select(c =>
            {
                var item = items[c.Log.EntityId];
                return new RecentActivityDto(
                    item.Project, item.Id, item.Code, item.Title, Enum.Parse<WorkItemStatus>(c.Status!.New!),
                    c.Log.PerformedBy, c.Log.CreatedAt);
            })
            .ToList();
    }
}
