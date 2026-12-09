using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Application.WorkItems;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.WorkItems;

/// <summary>
/// "Görevlerim" (GET /api/v1/my-work-items; docs/work-items.md → 4.2a): the signed-in user's work items in every project.
/// Every test uses a new user, so the lists hold only that test's items.
/// </summary>
[Collection("Database")]
public class MyWorkItemsTests(DatabaseFixture database)
{
    private static readonly PageRequest FirstPage = new() { Page = 1, PageSize = 100 };
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<PagedResult<MyWorkItemDto>> MineAsync(
        int userId, MyWorkItemFilter? filter = null, PageRequest? page = null, int? tenantId = null)
    {
        await using var scope = tenantId is { } id ? database.CreateScope(id) : database.CreateScope();
        var service = new WorkItemService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            tenantId is { } tenant ? new TestUser(userId, tenant) : new TestUser(userId),
            new RecordingNotificationService(),
            TimeProvider.System);
        return await service.ListMineAsync(filter ?? new MyWorkItemFilter(), page ?? FirstPage, CancellationToken.None);
    }

    private async Task<int> NewUserAsync(int? tenantId = null) =>
        (await TestUsers.CreateAsync(database, password: null, tenantId: tenantId)).Id;

    private async Task<int> ItemAsync(
        int projectId, int userId, string title, WorkItemStatus status = WorkItemStatus.Todo, DateOnly? due = null)
    {
        var id = await TestWorkItems.CreateAsync(database, projectId, title, status, assigneeIds: [userId]);
        if (due is { } date)
        {
            await using var scope = database.CreateScope();
            await scope.ServiceProvider.GetRequiredService<IApplicationDbContext>().WorkItems
                .Where(w => w.Id == id)
                .ExecuteUpdateAsync(s => s.SetProperty(w => w.DueDate, date));
        }

        return id;
    }

    [Fact]
    public async Task ListMine_ItemsOfEveryProject_OverdueFirstThenByDueDate()
    {
        var me = await NewUserAsync();
        var first = await TestProjects.CreateAsync(database);
        var second = await TestProjects.CreateAsync(database, ProjectStatus.UnderReview);
        await ItemAsync(first, me, "Termini yok");
        await ItemAsync(second, me, "Gelecek hafta", due: Today.AddDays(7));
        await ItemAsync(first, me, "Gecikmiş", WorkItemStatus.InProgress, Today.AddDays(-2));
        await ItemAsync(second, me, "Yarın", due: Today.AddDays(1));

        var mine = await MineAsync(me);

        Assert.Equal(4, mine.TotalCount);
        Assert.Equal(["Gecikmiş", "Yarın", "Gelecek hafta", "Termini yok"], mine.Items.Select(i => i.Title));
        Assert.True(mine.Items[0].IsOverdue);
        Assert.Equal(first, mine.Items[0].Project.Id);
        Assert.Equal(ProjectStatus.UnderReview, mine.Items[1].Project.Status);
    }

    [Fact]
    public async Task ListMine_OthersItems_AreLeftOut()
    {
        var me = await NewUserAsync();
        var other = await NewUserAsync();
        var projectId = await TestProjects.CreateAsync(database);
        await ItemAsync(projectId, other, "Başkasının görevi");
        var mine = await ItemAsync(projectId, me, "Benim görevim");

        var list = await MineAsync(me);

        Assert.Equal([mine], list.Items.Select(i => i.Id));
    }

    [Fact]
    public async Task ListMine_ByDefault_LeavesOutFinishedItemsAndClosedProjects_IncludeFinishedAddsThem()
    {
        var me = await NewUserAsync();
        var open = await TestProjects.CreateAsync(database);
        var closed = await TestProjects.CreateAsync(database);
        await ItemAsync(open, me, "Açık");
        await ItemAsync(open, me, "Bitti", WorkItemStatus.Done, Today.AddDays(-5));
        await ItemAsync(open, me, "İptal", WorkItemStatus.Canceled);
        await ItemAsync(closed, me, "Kapanmış projede");
        await TestProjects.SetStatusAsync(database, closed, ProjectStatus.Closed);

        var byDefault = await MineAsync(me);
        var all = await MineAsync(me, new MyWorkItemFilter { IncludeFinished = true });

        Assert.Equal(["Açık"], byDefault.Items.Select(i => i.Title));
        Assert.Equal(4, all.TotalCount);
        // Unfinished first; a finished item is never overdue.
        Assert.Equal(WorkItemStatusCategory.NotStarted, all.Items[0].StatusCategory);
        Assert.False(all.Items.Single(i => i.Title == "Bitti").IsOverdue);
    }

    [Fact]
    public async Task ListMine_Filters_StatusOverdueAndText()
    {
        var me = await NewUserAsync();
        var projectId = await TestProjects.CreateAsync(database);
        var project = await TestProjects.GetAsync(database, projectId);
        await ItemAsync(projectId, me, "Depo ekranı", WorkItemStatus.InProgress);
        await ItemAsync(projectId, me, "Rapor", WorkItemStatus.Todo, Today.AddDays(-1));
        await ItemAsync(projectId, me, "Test", WorkItemStatus.InReview, Today);

        var inProgress = await MineAsync(me, new MyWorkItemFilter { Status = [WorkItemStatus.InProgress, WorkItemStatus.InReview] });
        var overdue = await MineAsync(me, new MyWorkItemFilter { Overdue = true });
        var byTitle = await MineAsync(me, new MyWorkItemFilter { Q = "depo" });
        var byProject = await MineAsync(me, new MyWorkItemFilter { Q = project.Name });

        Assert.Equal(["Test", "Depo ekranı"], inProgress.Items.Select(i => i.Title));
        Assert.Equal(["Rapor"], overdue.Items.Select(i => i.Title));   // due today is not late
        Assert.Equal(["Depo ekranı"], byTitle.Items.Select(i => i.Title));
        Assert.Equal(3, byProject.TotalCount);
    }

    [Fact]
    public async Task ListMine_BlockedApprovalAndMilestone_AreShown()
    {
        var me = await NewUserAsync();
        var projectId = await TestProjects.CreateAsync(database);
        var milestone = await TestWorkItems.CreateMilestoneAsync(database, projectId);
        var awaited = await TestWorkItems.CreateAsync(database, projectId, "Önce bu");
        var waiting = await TestWorkItems.CreateAsync(
            database, projectId, "Bekleyen", milestoneId: milestone, requiresApproval: true, assigneeIds: [me]);
        await TestWorkItems.LinkAsync(database, waiting, awaited);

        var row = (await MineAsync(me)).Items.Single();

        Assert.Equal(waiting, row.Id);
        Assert.True(row.IsBlocked);
        Assert.True(row.RequiresApproval);
        Assert.NotNull(row.MilestoneName);
    }

    [Fact]
    public async Task ListMine_IsPaged()
    {
        var me = await NewUserAsync();
        var projectId = await TestProjects.CreateAsync(database);
        for (var i = 1; i <= 5; i++)
        {
            await ItemAsync(projectId, me, $"Görev {i}");
        }

        var page = await MineAsync(me, page: new PageRequest { Page = 2, PageSize = 2 });

        Assert.Equal(5, page.TotalCount);
        Assert.Equal(2, page.Items.Count);
    }

    [Fact]
    public async Task ListMine_AnotherCompanysItems_AreNotSeen()
    {
        var me = await NewUserAsync();
        var denemeUser = await NewUserAsync(database.DenemeId);
        var denemeProject = await TestProjects.CreateAsync(database, tenantId: database.DenemeId);
        await TestWorkItems.CreateAsync(database, denemeProject, "Deneme görevi", assigneeIds: [denemeUser], tenantId: database.DenemeId);

        Assert.Equal(0, (await MineAsync(me)).TotalCount);
        Assert.Equal(1, (await MineAsync(denemeUser, tenantId: database.DenemeId)).TotalCount);
    }
}
