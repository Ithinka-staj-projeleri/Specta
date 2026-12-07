using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Dashboard;
using Isdlc.Application.Dashboard.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Identity;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Dashboard;

/// <summary>
/// Ekip iş yükü and "Termini bu hafta dolan açık konularım" (Faz 5 · F2) against the contract
/// (docs/dashboard-api.md → "Faz 5: bu hafta ve ekip iş yükü", F2-1…F2-5) on a real database.
/// Faz 8: work items in place of waiting steps. Every test creates its own users and projects, so only their own
/// records are counted for them.
/// Cross test (PLANNING.md): Baran → Dide's modules.
/// </summary>
[Collection("Database")]
public class TeamWorkloadCrossTests(DatabaseFixture database)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    // ---- Helpers ----

    private async Task<IReadOnlyList<TeamMemberWorkloadDto>> WorkloadAsync()
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await new TeamWorkloadService(db, TimeProvider.System).GetAsync(CancellationToken.None);
    }

    private async Task<TeamMemberWorkloadDto> RowAsync(int userId) => (await WorkloadAsync()).Single(w => w.User.Id == userId);

    private async Task<DashboardDto> DashboardAsync(int userId, DashboardScope scope = DashboardScope.Mine)
    {
        await using var serviceScope = database.CreateScope();
        var db = serviceScope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var service = new DashboardService(
            db, new TestUser(userId), TimeProvider.System, new TeamWorkloadService(db, TimeProvider.System));
        return await service.GetAsync(scope, CancellationToken.None);
    }

    private async Task<int> NewUserAsync(Permission? permission, string? name = null)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var user = new User
        {
            FullName = name ?? $"Çapraz {permission?.ToString() ?? "Üye"}",
            Email = $"workload-{Guid.NewGuid():N}@isdlc.local",
            Permissions = permission is { } given ? [new UserPermission { Permission = given }] : [],
            CreatedAt = DateTime.UtcNow,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>A project in the status, with the owner given (null: nobody assigned).</summary>
    private async Task<int> NewProjectAsync(
        int? ownerId = null, ProjectStatus status = ProjectStatus.Active,
        ProjectKind kind = ProjectKind.Request)
    {
        var projectId = await TestProjects.CreateAsync(database, status, kind: kind);
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var project = await db.Projects.SingleAsync(p => p.Id == projectId);
        project.OwnerId = ownerId;
        await db.SaveChangesAsync();
        return projectId;
    }

    private async Task<int> AddIssueAsync(
        int projectId, string code, int? ownerUserId, DateOnly? due = null, OpenIssueStatus status = OpenIssueStatus.Open)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var issue = new OpenIssue
        {
            ProjectId = projectId, Code = code, Type = OpenIssueType.Action, Title = $"Konu {code}",
            OwnerUserId = ownerUserId, OwnerName = ownerUserId is null ? "Müşteri BT" : null,
            DueDate = due, Status = status, ClosedAt = status == OpenIssueStatus.Closed ? DateTime.UtcNow : null,
        };
        db.OpenIssues.Add(issue);
        await db.SaveChangesAsync();
        return issue.Id;
    }

    // ---- Work items (Faz 8, in place of waiting steps) ----

    [Fact]
    public async Task WorkItems_CountForEveryAssignee_OnlyUntilFinished()
    {
        var first = await NewUserAsync(Permission.Analysis);
        var second = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync();
        await TestWorkItems.CreateAsync(database, projectId, assigneeIds: [first, second]);
        await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.InReview, assigneeIds: [first]);
        await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.Done, assigneeIds: [first, second]);

        Assert.Equal((2, 0), ((await RowAsync(first)).OpenWorkItems, (await RowAsync(first)).OverdueWorkItems));
        Assert.Equal(1, (await RowAsync(second)).OpenWorkItems);
    }

    // ---- Only open records (F2-2) ----

    [Theory]
    [InlineData(ProjectStatus.Postponed)]
    [InlineData(ProjectStatus.Rejected)]
    public async Task Workload_RecordThatTakesNoRecords_CountsNothing(ProjectStatus status)
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var projectId = await NewProjectAsync(ownerId: analyst);
        await AddIssueAsync(projectId, "AK-001", analyst, Today.AddDays(-3));
        await TestWorkItems.CreateAsync(database, projectId, assigneeIds: [analyst]);

        // A postponed or rejected record waits for nobody (docs/work-items.md → 3.5).
        await TestProjects.SetStatusAsync(database, projectId, status);

        var row = await RowAsync(analyst);
        Assert.Equal((0, 0, 0), (row.OpenIssues, row.OverdueOpenIssues, row.OpenWorkItems));
    }

    [Fact]
    public async Task Workload_EveryKindCounts_ProcessImprovementToo()
    {
        var developer = await NewUserAsync(null);
        var proposalId = await NewProjectAsync(kind: ProjectKind.Improvement);
        await AddIssueAsync(proposalId, "AK-001", developer);

        Assert.Equal(1, (await RowAsync(developer)).OpenIssues);
    }

    [Fact]
    public async Task Workload_OutsideOwner_IsNobodysLoad()
    {
        var developer = await NewUserAsync(null);
        var projectId = await NewProjectAsync();
        await AddIssueAsync(projectId, "AK-001", developer, Today.AddDays(-1));
        await AddIssueAsync(projectId, "AK-002", ownerUserId: null, Today.AddDays(-1));   // "Müşteri BT", outside the system

        var row = await RowAsync(developer);
        Assert.Equal((1, 1), (row.OpenIssues, row.OverdueOpenIssues));
    }

    [Fact]
    public async Task Workload_DueToday_IsNotOverdue()
    {
        var developer = await NewUserAsync(null);
        var projectId = await NewProjectAsync();
        await AddIssueAsync(projectId, "AK-001", developer, Today);

        var row = await RowAsync(developer);
        Assert.Equal((1, 0), (row.OpenIssues, row.OverdueOpenIssues));
    }

    // ---- Order (F2-5) and scope (F2-4) ----

    [Fact]
    public async Task Workload_Order_BusiestThenMostOverdueThenTurkishName()
    {
        // Nobody has a work item: only their open issues tell them apart.
        var tolga = await NewUserAsync(null, "Tolga Çapraz");
        var sule = await NewUserAsync(null, "Şule Çapraz");     // Ş comes before T in Turkish
        var busy = await NewUserAsync(null, "Zeynep Çapraz");
        var late = await NewUserAsync(null, "Ahmet Çapraz");
        var projectId = await NewProjectAsync();
        await AddIssueAsync(projectId, "AK-001", busy);
        await AddIssueAsync(projectId, "AK-002", busy);
        await AddIssueAsync(projectId, "AK-003", late, Today.AddDays(-1));
        await AddIssueAsync(projectId, "AK-004", sule);
        await AddIssueAsync(projectId, "AK-005", tolga);

        int[] mine = [tolga, sule, busy, late];
        var order = (await WorkloadAsync()).Select(w => w.User.Id).Where(mine.Contains);

        Assert.Equal([busy, late, sule, tolga], order);
    }

    [Fact]
    public async Task Dashboard_TeamWorkload_IsTheSharedServicesRows_ForEveryScope()
    {
        var me = await NewUserAsync(null);
        var projectId = await NewProjectAsync();
        await AddIssueAsync(projectId, "AK-001", me, Today.AddDays(-2));

        var shared = await WorkloadAsync();
        var mine = (await DashboardAsync(me, DashboardScope.Mine)).TeamWorkload;
        var all = (await DashboardAsync(me, DashboardScope.All)).TeamWorkload;

        // The dashboard, the person profile and the owner suggestion (F9) show the same numbers.
        // Rows are compared by value: the permission lists are new lists on each read.
        static object Row(TeamMemberWorkloadDto w) =>
            (w.User, string.Join(",", w.Permissions), w.OpenIssues, w.OverdueOpenIssues, w.OpenWorkItems, w.OverdueWorkItems);
        Assert.Equal(shared.Select(Row), mine.Select(Row));
        Assert.Equal(shared.Select(Row), all.Select(Row));
    }

    // ---- Due this week (F2-1) ----

    [Fact]
    public async Task DueThisWeek_PostponedProject_IsLeftOut_InProgressIncluded()
    {
        var me = await NewUserAsync(null);
        var active = await NewProjectAsync();
        var postponed = await NewProjectAsync(status: ProjectStatus.Postponed);
        var inProgress = await AddIssueAsync(active, "AK-001", me, Today, OpenIssueStatus.InProgress);
        await AddIssueAsync(postponed, "AK-001", me, Today);

        var list = (await DashboardAsync(me)).MyOpenIssuesDueThisWeek;

        Assert.Equal([inProgress], list.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task DueThisWeek_MoreThanTen_ListsTenAndCountsAll()
    {
        var me = await NewUserAsync(null);
        var projectId = await NewProjectAsync();
        for (var i = 1; i <= 12; i++)
        {
            await AddIssueAsync(projectId, $"AK-{i:000}", me, Today);
        }

        var list = (await DashboardAsync(me)).MyOpenIssuesDueThisWeek;

        Assert.Equal((12, DashboardService.ListSize), (list.TotalCount, list.Items.Count));
    }
}
