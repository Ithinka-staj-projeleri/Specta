using Isdlc.Application.Assessment;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Dashboard;
using Isdlc.Application.Dashboard.Dtos;
using Isdlc.Application.Risks;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Assessment;
using Isdlc.Domain.Identity;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Risks;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Dashboard;

/// <summary>
/// The dashboard on a real database. All tests share one database, so "all projects" numbers change as other
/// tests add projects. Each test therefore creates its own users and projects and checks the user's own lists
/// and the "mine" scope, which only they can affect. Expectations: docs/dashboard-api.md; Faz 8 (statuses and work
/// items in place of steps and stages): docs/work-items.md → 9.
/// </summary>
[Collection("Database")]
public class DashboardServiceTests(DatabaseFixture database)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<DashboardDto> AsAsync(int? userId, DashboardScope scope = DashboardScope.Mine)
    {
        await using var scope2 = database.CreateScope();
        var db = scope2.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var service = new DashboardService(
            db, new TestUser(userId), TimeProvider.System, new TeamWorkloadService(db, TimeProvider.System));
        return await service.GetAsync(scope, CancellationToken.None);
    }

    /// <summary>A user of this test only, so seed users and other tests are not affected.</summary>
    private async Task<int> NewUserAsync(Permission permission)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var user = new User
        {
            FullName = $"Test {permission}",
            Email = $"dashboard-{Guid.NewGuid():N}@isdlc.local",
            Permissions = [new UserPermission { Permission = permission }],
            CreatedAt = DateTime.UtcNow,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>A new project assigned to the given person (null: nobody assigned).</summary>
    private async Task<int> NewProjectAsync(
        int? ownerId, ProjectStatus status = ProjectStatus.Active, DateOnly? dueDate = null,
        RequestSource source = RequestSource.Internal)
    {
        var projectId = await TestProjects.CreateAsync(database, status, source);
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var project = await db.Projects.SingleAsync(p => p.Id == projectId);
        project.DueDate = dueDate;
        await db.SaveChangesAsync();
        await TestProjects.SetAssigneesAsync(database, projectId, ownerId is { } id ? [id] : []);
        return projectId;
    }

    private async Task<int> AddOpenIssueAsync(
        int projectId, string code, int ownerUserId, DateOnly? dueDate, OpenIssueStatus status = OpenIssueStatus.Open)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var issue = new OpenIssue
        {
            ProjectId = projectId,
            Code = code,
            Type = OpenIssueType.Action,
            Title = $"Konu {code}",
            OwnerUserId = ownerUserId,
            DueDate = dueDate,
            Status = status,
            ClosedAt = status == OpenIssueStatus.Closed ? DateTime.UtcNow : null,
        };
        db.OpenIssues.Add(issue);
        await db.SaveChangesAsync();
        return issue.Id;
    }

    /// <summary>A work item, then its status changed as a user would: the change is in the audit log.</summary>
    private async Task<int> ItemMovedToAsync(int projectId, string title, params WorkItemStatus[] statuses)
    {
        var id = await TestWorkItems.CreateAsync(database, projectId, title);
        foreach (var status in statuses)
        {
            await using var scope = database.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            (await db.WorkItems.SingleAsync(w => w.Id == id)).Status = status;
            await db.SaveChangesAsync();
        }

        return id;
    }

    // ---- Who is signed in ----

    [Fact]
    public async Task Get_NotSignedIn_ThrowsForbidden()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => AsAsync(null));
    }

    // ---- My work items (Faz 8, in place of my waiting steps) ----

    [Fact]
    public async Task MyWorkItems_AssignedNotFinishedOnOpenProjects_OverdueFirst()
    {
        var me = await NewUserAsync(Permission.Analysis);
        var other = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: null);
        var postponedId = await NewProjectAsync(ownerId: null, status: ProjectStatus.Postponed);

        var noDue = await TestWorkItems.CreateAsync(database, projectId, "Tarihsiz", assigneeIds: [me, other]);
        var late = await TestWorkItems.CreateAsync(database, projectId, "Geciken", status: WorkItemStatus.InProgress, assigneeIds: [me]);
        await SetDueAsync(late, Today.AddDays(-2));
        await TestWorkItems.CreateAsync(database, projectId, "Bitti", status: WorkItemStatus.Done, assigneeIds: [me]);
        await TestWorkItems.CreateAsync(database, projectId, "Başkasının", assigneeIds: [other]);
        await TestWorkItems.CreateAsync(database, postponedId, "Ertelenen projede", assigneeIds: [me]);

        var dashboard = await AsAsync(me);

        Assert.Equal(2, dashboard.Summary.MyOpenWorkItems);
        Assert.Equal([late, noDue], dashboard.MyWorkItems.Items.Select(x => x.Id));
        Assert.True(dashboard.MyWorkItems.Items[0].IsOverdue);
        Assert.Equal(WorkItemStatus.InProgress, dashboard.MyWorkItems.Items[0].Status);
    }

    [Fact]
    public async Task MyWorkItems_WaitingForAnUnfinishedItem_IsBlocked()
    {
        var me = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: null);
        var first = await TestWorkItems.CreateAsync(database, projectId, "Önce");
        var second = await TestWorkItems.CreateAsync(database, projectId, "Sonra", assigneeIds: [me]);
        await TestWorkItems.LinkAsync(database, second, waitsForId: first);

        var item = Assert.Single((await AsAsync(me)).MyWorkItems.Items);

        Assert.Equal(second, item.Id);
        Assert.True(item.IsBlocked);
    }

    // ---- Summary and statuses ("mine" scope) ----

    [Fact]
    public async Task Summary_Mine_CountsOnlyTheUsersProjects()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var manager = await NewUserAsync(Permission.ProjectManagement);
        await NewProjectAsync(ownerId: analyst, status: ProjectStatus.UnderReview);
        await NewProjectAsync(ownerId: analyst, status: ProjectStatus.UnderReview);
        await NewProjectAsync(ownerId: analyst, status: ProjectStatus.Planned);
        await NewProjectAsync(ownerId: analyst);                         // the same count again
        await NewProjectAsync(ownerId: analyst, dueDate: Today.AddDays(-1));              // late
        await NewProjectAsync(ownerId: analyst, status: ProjectStatus.Closed, dueDate: Today.AddDays(-9)); // finished: never late
        await NewProjectAsync(ownerId: analyst, status: ProjectStatus.Lost);
        await NewProjectAsync(ownerId: manager);                         // someone else's

        var dashboard = await AsAsync(analyst);

        Assert.Equal(DashboardScope.Mine, dashboard.Scope);
        Assert.Equal(2, dashboard.Summary.WaitingRequests);
        Assert.Equal(3, dashboard.Summary.ActiveProjects);
        Assert.Equal(1, dashboard.Summary.OverdueProjects);
        Assert.Equal(new FinishedThisYearDto(1, 1, 0, 0), dashboard.Summary.FinishedThisYear);

        // Every status, empty ones too, by category: Değerlendirmede first.
        Assert.Equal(Enum.GetValues<ProjectStatus>().Length, dashboard.Statuses.Count);
        Assert.Equal(ProjectStatus.UnderReview, dashboard.Statuses[0].Status);
        int CountOf(ProjectStatus s) => dashboard.Statuses.Single(x => x.Status == s).Count;
        Assert.Equal((2, 1, 2, 1, 1, 0), (CountOf(ProjectStatus.UnderReview), CountOf(ProjectStatus.Planned),
            CountOf(ProjectStatus.Active), CountOf(ProjectStatus.Closed), CountOf(ProjectStatus.Lost), CountOf(ProjectStatus.Rejected)));
    }

    [Fact]
    public async Task Summary_Mine_ProjectsWithTheUsersWorkItemOrOpenIssue_AreTheirsToo()
    {
        // Someone who is never analyst or manager (a marketer with one task and one open issue).
        var marketer = await NewUserAsync(Permission.Analysis);
        var analyst = await NewUserAsync(Permission.Analysis);
        var withItem = await NewProjectAsync(ownerId: analyst);
        var withIssue = await NewProjectAsync(ownerId: analyst, status: ProjectStatus.UnderReview);
        await NewProjectAsync(ownerId: analyst, status: ProjectStatus.Planned);                // nothing of theirs
        await TestWorkItems.CreateAsync(database, withItem, "Lansman sayfası", WorkItemStatus.Done, assigneeIds: [marketer]);
        await AddOpenIssueAsync(withIssue, "AK-001", marketer, dueDate: null, OpenIssueStatus.Closed);

        var mine = await AsAsync(marketer);
        var all = await AsAsync(marketer, DashboardScope.All);

        // A finished item and a closed issue still make the project theirs: they worked on it.
        Assert.Equal((1, 1), (mine.Summary.WaitingRequests, mine.Summary.ActiveProjects));
        Assert.True(all.Summary.WaitingRequests >= 1 && all.Summary.ActiveProjects >= 2);
    }

    [Fact]
    public async Task Summary_Mine_SomeoneElsesWorkItemOrIssue_DoesNotCount()
    {
        var me = await NewUserAsync(Permission.Analysis);
        var other = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: other);
        await TestWorkItems.CreateAsync(database, projectId, "Başkasının görevi", assigneeIds: [other]);
        await AddOpenIssueAsync(projectId, "AK-001", other, dueDate: null);

        var mine = await AsAsync(me);

        Assert.Equal((0, 0), (mine.Summary.WaitingRequests, mine.Summary.ActiveProjects));
    }

    [Fact]
    public async Task Summary_FinishedLastYear_IsNotCounted()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: analyst, status: ProjectStatus.Rejected);
        var lastYear = new DateTime(DateTime.UtcNow.Year - 1, 6, 1, 9, 0, 0, DateTimeKind.Utc);
        await using (var scope = database.CreateScope())
        {
            // Straight to the database: saving through EF would set UpdatedAt to now.
            await scope.ServiceProvider.GetRequiredService<IApplicationDbContext>().Projects
                .Where(p => p.Id == projectId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAt, lastYear).SetProperty(p => p.UpdatedAt, lastYear));
        }

        var dashboard = await AsAsync(analyst);

        Assert.Equal(new FinishedThisYearDto(0, 0, 0, 0), dashboard.Summary.FinishedThisYear);
    }

    [Fact]
    public async Task WorkItems_Mine_OpenProjectsByCategory()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: analyst);
        var closedId = await NewProjectAsync(ownerId: analyst, status: ProjectStatus.Closed);
        await TestWorkItems.CreateAsync(database, projectId);
        await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.Todo);
        await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.InProgress);
        await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.InReview);
        await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.Done);
        await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.Duplicate);
        await TestWorkItems.CreateAsync(database, closedId, status: WorkItemStatus.Todo);   // closed project: not counted

        var dashboard = await AsAsync(analyst);

        Assert.Equal(new WorkItemCategoryCountsDto(Waiting: 1, NotStarted: 1, Started: 2, Completed: 1, Canceled: 1),
            dashboard.WorkItems);
    }

    // ---- Open issues ----

    [Fact]
    public async Task MyOpenIssues_NotClosedOnOpenProjects_OverdueFirst()
    {
        var owner = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: null, status: ProjectStatus.UnderReview);
        var closedProjectId = await NewProjectAsync(ownerId: null, status: ProjectStatus.Closed);
        var noDue = await AddOpenIssueAsync(projectId, "AK-001", owner, null);
        var later = await AddOpenIssueAsync(projectId, "AK-002", owner, Today.AddDays(5));
        var late = await AddOpenIssueAsync(projectId, "AK-003", owner, Today.AddDays(-1));
        await AddOpenIssueAsync(projectId, "AK-004", owner, Today.AddDays(-3), OpenIssueStatus.Closed);
        await AddOpenIssueAsync(closedProjectId, "AK-001", owner, Today.AddDays(-3));

        var dashboard = await AsAsync(owner);

        Assert.Equal(3, dashboard.MyOpenIssues.TotalCount);
        Assert.Equal([late, later, noDue], dashboard.MyOpenIssues.Items.Select(x => x.Id));
        Assert.True(dashboard.MyOpenIssues.Items[0].IsOverdue);
        Assert.Equal("Test Analysis", dashboard.MyOpenIssues.Items[0].Owner.Name);
    }

    [Fact]
    public async Task OverdueOpenIssues_Mine_OnlyOpenProjectsAndNotClosed()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var owner = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: analyst);
        var closedProjectId = await NewProjectAsync(ownerId: analyst, status: ProjectStatus.Closed);
        var oldest = await AddOpenIssueAsync(projectId, "AK-001", owner, Today.AddDays(-10));
        var late = await AddOpenIssueAsync(projectId, "AK-002", owner, Today.AddDays(-1));
        await AddOpenIssueAsync(projectId, "AK-003", owner, Today);                                 // due today: not late
        await AddOpenIssueAsync(projectId, "AK-004", owner, Today.AddDays(-5), OpenIssueStatus.Closed);
        await AddOpenIssueAsync(closedProjectId, "AK-001", owner, Today.AddDays(-5));

        var dashboard = await AsAsync(analyst);

        Assert.Equal(2, dashboard.Summary.OverdueOpenIssues);
        Assert.Equal([oldest, late], dashboard.OverdueOpenIssues.Items.Select(x => x.Id));
    }

    // ---- Due this week and team workload (Faz 5 · F2) ----

    [Fact]
    public async Task MyOpenIssuesDueThisWeek_MineNotClosed_FromTodayToSunday()
    {
        var me = await NewUserAsync(Permission.Analysis);
        var someoneElse = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: null);
        var endOfWeek = TeamWorkloadRules.EndOfWeek(Today);

        var dueToday = await AddOpenIssueAsync(projectId, "AK-001", me, Today);
        var dueSunday = await AddOpenIssueAsync(projectId, "AK-002", me, endOfWeek);
        await AddOpenIssueAsync(projectId, "AK-003", me, Today.AddDays(-1));                 // overdue: its own list
        await AddOpenIssueAsync(projectId, "AK-004", me, endOfWeek.AddDays(1));             // next week
        await AddOpenIssueAsync(projectId, "AK-005", me, null);                             // no due date
        await AddOpenIssueAsync(projectId, "AK-006", me, Today, OpenIssueStatus.Closed);    // closed
        await AddOpenIssueAsync(projectId, "AK-007", someoneElse, Today);                   // not mine

        var list = (await AsAsync(me)).MyOpenIssuesDueThisWeek;

        Assert.Equal(2, list.TotalCount);
        Assert.Equal([dueToday, dueSunday], list.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task MyOpenIssuesDueThisWeek_ClosedProject_IsLeftOut()
    {
        var me = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: null, status: ProjectStatus.Closed);
        await AddOpenIssueAsync(projectId, "AK-001", me, Today);

        Assert.Equal(0, (await AsAsync(me)).MyOpenIssuesDueThisWeek.TotalCount);
    }

    [Fact]
    public async Task TeamWorkload_ListsTheUserWithTheirOpenIssuesAndWorkItems()
    {
        var member = await NewUserAsync(Permission.Analysis);
        var openProject = await NewProjectAsync(ownerId: null);
        var closedProject = await NewProjectAsync(ownerId: null, status: ProjectStatus.Closed);
        await AddOpenIssueAsync(openProject, "AK-001", member, Today.AddDays(-2));
        await AddOpenIssueAsync(openProject, "AK-002", member, null, OpenIssueStatus.InProgress);
        await AddOpenIssueAsync(openProject, "AK-003", member, null, OpenIssueStatus.Closed);
        await AddOpenIssueAsync(closedProject, "AK-001", member, Today.AddDays(-2));    // closed project: not counted
        await TestWorkItems.CreateAsync(database, openProject, assigneeIds: [member]);

        var row = Assert.Single((await AsAsync(member)).TeamWorkload, w => w.User.Id == member);

        Assert.Equal([Permission.Analysis], row.Permissions);
        Assert.Equal((2, 1, 1, 0), (row.OpenIssues, row.OverdueOpenIssues, row.OpenWorkItems, row.OverdueWorkItems));
    }

    [Fact]
    public async Task TeamWorkload_SameForEveryScope_InactiveUsersLeftOut()
    {
        var me = await NewUserAsync(Permission.Analysis);
        var inactive = await NewUserAsync(Permission.Analysis);
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            (await db.Users.SingleAsync(u => u.Id == inactive)).IsActive = false;
            await db.SaveChangesAsync();
        }

        var mine = await AsAsync(me, DashboardScope.Mine);
        var all = await AsAsync(me, DashboardScope.All);

        Assert.Equal(mine.TeamWorkload.Select(w => w.User.Id), all.TeamWorkload.Select(w => w.User.Id));
        Assert.DoesNotContain(all.TeamWorkload, w => w.User.Id == inactive);
        Assert.Contains(all.TeamWorkload, w => w.User.Id == me);
    }

    // ---- Recent activity (work item status changes) ----

    [Fact]
    public async Task RecentActivity_Mine_NewestStatusChangesFromTheUsersProjects()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: analyst);
        var otherProjectId = await NewProjectAsync(ownerId: null);
        var first = await ItemMovedToAsync(projectId, "Kapsam", WorkItemStatus.Todo);
        var second = await ItemMovedToAsync(projectId, "Teklif", WorkItemStatus.InProgress, WorkItemStatus.Done);
        await ItemMovedToAsync(otherProjectId, "Başka", WorkItemStatus.Done);

        var dashboard = await AsAsync(analyst);

        Assert.Equal(
            [(second, WorkItemStatus.Done), (second, WorkItemStatus.InProgress), (first, WorkItemStatus.Todo)],
            dashboard.RecentActivity.Select(x => (x.WorkItemId, x.Status)));
        Assert.All(dashboard.RecentActivity, x => Assert.Equal(projectId, x.Project.Id));
        Assert.Equal("Teklif", dashboard.RecentActivity[0].Title);
    }

    // ---- High risks (decisions 10 and 11) ----

    [Fact]
    public async Task HighRisks_Mine_OnlyOpenHighRisksOnOpenProjects_HighestScoreFirst()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var owner = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: analyst);
        var closedProjectId = await NewProjectAsync(ownerId: analyst, status: ProjectStatus.Closed);
        await AddRiskAsync(projectId, "RSK-001", 3, 5, owner, RiskStatus.Monitoring);  // 15: high (lowest high score)
        await AddRiskAsync(projectId, "RSK-002", 4, 4, owner);                         // 16: high
        await AddRiskAsync(projectId, "RSK-003", 3, 4, owner);                         // 12: medium
        await AddRiskAsync(projectId, "RSK-004", 5, 5, owner, RiskStatus.Closed);      // closed
        await AddRiskAsync(closedProjectId, "RSK-001", 5, 5, owner);                   // project not open

        var dashboard = await AsAsync(analyst);

        Assert.Equal(2, dashboard.Summary.HighRisks);
        Assert.Equal(2, dashboard.HighRisks.TotalCount);
        Assert.Equal(["RSK-002", "RSK-001"], dashboard.HighRisks.Items.Select(x => x.Code));
        var first = dashboard.HighRisks.Items[0];
        Assert.Equal(16, first.Score);
        Assert.Equal(RiskSeverity.High, RiskRules.SeverityOf(first.Score));
        Assert.Equal(projectId, first.Project.Id);
        Assert.Equal("Test Analysis", first.Owner.FullName);
        Assert.Equal(RiskStatus.Monitoring, dashboard.HighRisks.Items[1].Status);
    }

    // ---- Levels (decision 12) ----

    [Fact]
    public async Task Levels_Mine_CountsOpenRecordsByAppliedLevel()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        await SetLevelAsync(await NewProjectAsync(ownerId: analyst, status: ProjectStatus.UnderReview), 1);
        await SetLevelAsync(await NewProjectAsync(ownerId: analyst, status: ProjectStatus.Planned), 2);
        await SetLevelAsync(await NewProjectAsync(ownerId: analyst), 2);
        await NewProjectAsync(ownerId: analyst, status: ProjectStatus.UnderReview);                       // not set yet
        await SetLevelAsync(await NewProjectAsync(ownerId: analyst, status: ProjectStatus.Closed), 3);    // not open

        var dashboard = await AsAsync(analyst);

        Assert.Equal(new LevelCountsDto(1, 2, 0, 1), dashboard.Levels);
        var levels = dashboard.Levels;
        Assert.Equal(
            dashboard.Summary.WaitingRequests + dashboard.Summary.ActiveProjects,
            levels.Level1 + levels.Level2 + levels.Level3 + levels.NotSet);
    }

    // ---- Customer fit queue (decision 13, docs/assessment-api.md → Gösterge paneli) ----

    [Fact]
    public async Task AcceptanceQueue_Mine_ExternalRequestsUnderReview_WithRatingOnceFullyAnswered()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var notAnswered = await ExternalRequestAsync(analyst);
        var fit = await ExternalRequestAsync(analyst);
        var conditional = await ExternalRequestAsync(analyst);
        var partly = await ExternalRequestAsync(analyst);
        var accepted = await NewProjectAsync(analyst, status: ProjectStatus.Active, source: RequestSource.External);
        var internalRequest = await NewProjectAsync(analyst, status: ProjectStatus.UnderReview);
        await AnswerFitAsync(fit, q => TestQuestionnaires.Points(q, 9));
        await AnswerFitAsync(conditional, q => TestQuestionnaires.Points(q, 7));
        var answeredFive = 0;
        await AnswerFitAsync(partly, q => answeredFive++ < 5 ? TestQuestionnaires.Points(q, 10) : null);
        await AnswerFitAsync(accepted, q => TestQuestionnaires.Points(q, 10));

        var dashboard = await AsAsync(analyst);

        // Oldest request first: the order they were opened in.
        Assert.Equal(4, dashboard.AcceptanceQueue.TotalCount);
        Assert.Equal([notAnswered, fit, conditional, partly], dashboard.AcceptanceQueue.Items.Select(x => x.Project.Id));
        Assert.DoesNotContain(dashboard.AcceptanceQueue.Items, x => x.Project.Id == internalRequest);
        var items = dashboard.AcceptanceQueue.Items;

        Assert.Equal((0, 10, 0, (CustomerFitRating?)null),
            (items[0].AnsweredCount, items[0].QuestionCount, items[0].Score, items[0].Rating));
        Assert.Equal((10, 90, (CustomerFitRating?)CustomerFitRating.Fit),
            (items[1].AnsweredCount, items[1].Score, items[1].Rating));
        Assert.Equal((70, (CustomerFitRating?)CustomerFitRating.ConditionallyFit), (items[2].Score, items[2].Rating));
        Assert.Equal((5, 50, (CustomerFitRating?)null), (items[3].AnsweredCount, items[3].Score, items[3].Rating));
    }

    [Fact]
    public async Task AcceptanceQueue_MatchesTheSurveyResult()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var projectId = await ExternalRequestAsync(analyst);
        var points = new Queue<int>([10, 2, 8, 0, 5, 6, 9, 3, 7, 4]); // 54
        await AnswerFitAsync(projectId, q => TestQuestionnaires.Points(q, points.Dequeue()));

        var dashboard = await AsAsync(analyst);

        // The dashboard and the Seviye & Uygunluk tab use the same rules and bands, so they always show the same result.
        var item = Assert.Single(dashboard.AcceptanceQueue.Items, x => x.Project.Id == projectId);
        Assert.Equal((54, (CustomerFitRating?)CustomerFitRating.Risky), (item.Score, item.Rating));
    }

    // ---- Helpers ----

    private Task<int> ExternalRequestAsync(int analystId) =>
        NewProjectAsync(analystId, status: ProjectStatus.UnderReview, source: RequestSource.External);

    private async Task SetLevelAsync(int projectId, int level)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var project = await db.Projects.SingleAsync(p => p.Id == projectId);
        project.Level = level;
        await db.SaveChangesAsync();
    }

    private async Task SetDueAsync(int workItemId, DateOnly due)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        (await db.WorkItems.SingleAsync(w => w.Id == workItemId)).DueDate = due;
        await db.SaveChangesAsync();
    }

    private async Task AddRiskAsync(
        int projectId, string code, int probability, int impact, int ownerUserId, RiskStatus status = RiskStatus.Open)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        db.Risks.Add(new Risk
        {
            ProjectId = projectId,
            Code = code,
            Title = $"Risk {code}",
            Category = RiskCategory.Technical,
            Probability = probability,
            Impact = impact,
            OwnerUserId = ownerUserId,
            Status = status,
        });
        await db.SaveChangesAsync();
    }

    private Task AnswerFitAsync(int projectId, Func<Domain.QuestionBank.Question, Domain.QuestionBank.QuestionOption?> choose) =>
        TestQuestionnaires.AnswerAsync(database, projectId, CustomerFitRules.SetCode, RequestSource.External, choose);
}
