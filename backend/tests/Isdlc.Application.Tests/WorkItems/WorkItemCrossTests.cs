using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Application.WorkItems;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.WorkItems;

/// <summary>
/// Work items and milestones (Faz 8 · B2) against their contract (docs/work-items.md → 3.1–3.7, 4.1–4.3) on a real
/// database: the edges the module's own tests leave out. Which project statuses take work items, records of another
/// project or company, who may be an assignee, the approval and waiting rules at their limits, bulk changes and the list
/// filters. Every test creates its own project. Cross test (PLANNING.md): Dide → Erva's modules.
/// Seed users: Elif (Analysis), Mert (Approval), Ayşe (Project management), Can (none of these).
/// </summary>
[Collection("Database")]
public class WorkItemCrossTests(DatabaseFixture database)
{
    private static readonly PageRequest FirstPage = new() { Page = 1, PageSize = 100 };

    private async Task<T> AsAsync<T>(string email, Func<IWorkItemService, Task<T>> action, int? tenantId = null)
    {
        var userId = await TestProjects.UserIdAsync(database, email, tenantId);
        await using var scope = tenantId is { } id ? database.CreateScope(id) : database.CreateScope();
        var service = new WorkItemService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            tenantId is { } tenant ? new TestUser(userId, tenant) : new TestUser(userId),
            new RecordingNotificationService(),
            TimeProvider.System);
        return await action(service);
    }

    private async Task<T> AsMilestonesAsync<T>(string email, Func<IMilestoneService, Task<T>> action)
    {
        var userId = await TestProjects.UserIdAsync(database, email);
        await using var scope = database.CreateScope();
        return await action(new MilestoneService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(userId)));
    }

    private Task<WorkItemDto> GetAsync(int projectId, int id) =>
        AsAsync(TestProjects.Analyst, s => s.GetAsync(projectId, id, CancellationToken.None));

    private Task<WorkItemDto> CreateAsync(int projectId, SaveWorkItemDto form, string email = TestProjects.Analyst) =>
        AsAsync(email, s => s.CreateAsync(projectId, form, CancellationToken.None));

    private Task<WorkItemDto> SetStatusAsync(int projectId, int id, WorkItemStatus status, string email) =>
        AsAsync(email, async s =>
        {
            var item = await s.GetAsync(projectId, id, CancellationToken.None);
            return await s.UpdateAsync(projectId, id, Form(item, status), CancellationToken.None);
        });

    private Task<BulkResultDto> BulkAsync(int projectId, BulkWorkItemsDto request, string email = TestProjects.Analyst) =>
        AsAsync(email, s => s.BulkUpdateAsync(projectId, request, CancellationToken.None));

    private Task<PagedResult<WorkItemListItemDto>> ListAsync(int projectId, WorkItemFilter filter) =>
        AsAsync(TestProjects.Analyst, s => s.ListAsync(projectId, filter, FirstPage, CancellationToken.None));

    private static SaveWorkItemDto New(string title = "Çapraz test görevi", int? milestoneId = null, List<int>? assigneeIds = null) =>
        new() { Title = title, MilestoneId = milestoneId, AssigneeIds = assigneeIds };

    private static SaveWorkItemDto Form(WorkItemDto item, WorkItemStatus? status = null) => new()
    {
        Title = item.Title,
        Description = item.Description,
        MilestoneId = item.MilestoneId,
        Priority = item.Priority,
        DueDate = item.DueDate,
        AssigneeIds = item.Assignees.Select(a => a.Id).ToList(),
        LabelIds = item.Labels.Select(l => l.Id).ToList(),
        RequiresApproval = item.RequiresApproval,
        Status = status,
    };

    // ---- 3.5: which projects take work items ----

    [Theory]
    [InlineData(ProjectStatus.UnderReview)]
    [InlineData(ProjectStatus.Planned)]
    [InlineData(ProjectStatus.Active)]
    public async Task Create_ProjectThatTakesRecords_SavesTheItem(ProjectStatus status)
    {
        var projectId = await TestProjects.CreateAsync(database, status);

        var item = await CreateAsync(projectId, New());

        Assert.Equal(("GRV-001", WorkItemStatus.Backlog), (item.Code, item.Status));
    }

    [Theory]
    [InlineData(ProjectStatus.Postponed)]
    [InlineData(ProjectStatus.Rejected)]
    public async Task CreateUpdateAndBulk_ProjectThatTakesNoRecords_AreConflictsWithTheSharedMessage(ProjectStatus status)
    {
        var projectId = await TestProjects.CreateAsync(database);
        var itemId = await TestWorkItems.CreateAsync(database, projectId);
        var item = await GetAsync(projectId, itemId);
        await TestProjects.SetStatusAsync(database, projectId, status);

        var create = await Assert.ThrowsAsync<ConflictException>(() => CreateAsync(projectId, New()));
        var update = await Assert.ThrowsAsync<ConflictException>(() => AsAsync(TestProjects.Analyst,
            s => s.UpdateAsync(projectId, itemId, Form(item, WorkItemStatus.Todo), CancellationToken.None)));
        await Assert.ThrowsAsync<ConflictException>(() =>
            BulkAsync(projectId, new BulkWorkItemsDto { WorkItemIds = [itemId], Status = WorkItemStatus.Todo }));

        Assert.Equal(ProjectAccess.NotWritableMessage, create.Message);
        Assert.Equal(ProjectAccess.NotWritableMessage, update.Message);
        // Reading stays open: the project keeps its history.
        Assert.Equal(WorkItemStatus.Backlog, (await GetAsync(projectId, itemId)).Status);
    }

    [Fact]
    public async Task CreateMilestone_ClosedProject_IsAConflict()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.Closed);

        await Assert.ThrowsAsync<ConflictException>(() => AsMilestonesAsync(TestProjects.ProjectManager,
            s => s.CreateAsync(projectId, new SaveMilestoneDto { Name = "Kapanış" }, CancellationToken.None)));
    }

    // ---- Codes ----

    [Fact]
    public async Task Create_CodesAreNumberedPerProject()
    {
        var first = await TestProjects.CreateAsync(database);
        var second = await TestProjects.CreateAsync(database);

        var a1 = await CreateAsync(first, New());
        var a2 = await CreateAsync(first, New());
        var b1 = await CreateAsync(second, New());

        Assert.Equal(["GRV-001", "GRV-002", "GRV-001"], [a1.Code, a2.Code, b1.Code]);
    }

    // ---- 4: a record of another project or company is not found ----

    [Fact]
    public async Task GetAndUpdate_ItemOfAnotherProject_IsNotFound()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var otherProjectId = await TestProjects.CreateAsync(database);
        var itemId = await TestWorkItems.CreateAsync(database, otherProjectId);
        var item = await GetAsync(otherProjectId, itemId);

        await Assert.ThrowsAsync<NotFoundException>(() => GetAsync(projectId, itemId));
        await Assert.ThrowsAsync<NotFoundException>(() => AsAsync(TestProjects.Analyst,
            s => s.UpdateAsync(projectId, itemId, Form(item, WorkItemStatus.Todo), CancellationToken.None)));

        Assert.Equal(WorkItemStatus.Backlog, (await GetAsync(otherProjectId, itemId)).Status);
    }

    [Fact]
    public async Task Create_MilestoneOfAnotherProject_IsAFieldErrorOnMilestoneId()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var otherMilestone = await TestWorkItems.CreateMilestoneAsync(database, await TestProjects.CreateAsync(database));

        var error = await Assert.ThrowsAsync<FieldValidationException>(() =>
            CreateAsync(projectId, New(milestoneId: otherMilestone)));

        Assert.Equal(["Aşama bulunamadı."], error.Errors["milestoneId"]);
    }

    [Fact]
    public async Task UpdateMilestone_MilestoneOfAnotherProject_IsNotFound()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var otherMilestone = await TestWorkItems.CreateMilestoneAsync(database, await TestProjects.CreateAsync(database));

        await Assert.ThrowsAsync<NotFoundException>(() => AsMilestonesAsync(TestProjects.ProjectManager,
            s => s.UpdateAsync(projectId, otherMilestone, new SaveMilestoneDto { Name = "Başka" }, CancellationToken.None)));
    }

    [Fact]
    public async Task Get_ItemOfAnotherCompany_IsNotFound()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var itemId = await TestWorkItems.CreateAsync(database, projectId);

        // Deneme's analyst asks for Ithinka's project and item: the company filter hides both.
        await Assert.ThrowsAsync<NotFoundException>(() => AsAsync(TestTenants.DenemeAnalyst,
            s => s.GetAsync(projectId, itemId, CancellationToken.None), database.DenemeId));
    }

    // ---- Assignees: an active user of the company (2, İlişki tabloları) ----

    public enum OtherUser { Inactive, OtherCompany, PlatformAdministrator }

    [Theory]
    [InlineData(OtherUser.Inactive)]
    [InlineData(OtherUser.OtherCompany)]
    [InlineData(OtherUser.PlatformAdministrator)]
    public async Task CreateAndBulk_AssigneeWhoIsNotAnActiveUserOfTheCompany_IsAFieldError(OtherUser kind)
    {
        var projectId = await TestProjects.CreateAsync(database);
        var itemId = await TestWorkItems.CreateAsync(database, projectId);
        var user = kind switch
        {
            OtherUser.Inactive => await TestUsers.CreateAsync(database, null, isActive: false),
            OtherUser.OtherCompany => await TestUsers.CreateAsync(database, null, tenantId: database.DenemeId),
            _ => await TestUsers.CreateAsync(database, null, isPlatformAdmin: true),
        };

        var create = await Assert.ThrowsAsync<FieldValidationException>(() =>
            CreateAsync(projectId, New(assigneeIds: [user.Id])));
        var bulk = await Assert.ThrowsAsync<FieldValidationException>(() =>
            BulkAsync(projectId, new BulkWorkItemsDto { WorkItemIds = [itemId], AddAssigneeIds = [user.Id] }));

        Assert.True(create.Errors.ContainsKey("assigneeIds"));
        Assert.True(bulk.Errors.ContainsKey("addAssigneeIds"));
        Assert.Empty((await GetAsync(projectId, itemId)).Assignees);
    }

    [Fact]
    public async Task Create_SameAssigneeTwice_IsSavedOnce()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var can = await TestProjects.UserIdAsync(database, TestProjects.Developer);

        var item = await CreateAsync(projectId, New(assigneeIds: [can, can]));

        Assert.Equal([can], item.Assignees.Select(a => a.Id));
    }

    // ---- 3.1 / 3.2: the approval rule only guards Tamamlandı ----

    [Fact]
    public async Task Update_ApprovalItem_AnyoneMovesItButOnlyApprovalCompletes_AndAnyoneReopens()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var itemId = await TestWorkItems.CreateAsync(database, projectId, requiresApproval: true);

        await SetStatusAsync(projectId, itemId, WorkItemStatus.InProgress, TestProjects.Developer);
        await SetStatusAsync(projectId, itemId, WorkItemStatus.InReview, TestProjects.Developer);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            SetStatusAsync(projectId, itemId, WorkItemStatus.Done, TestProjects.Developer));
        var done = await SetStatusAsync(projectId, itemId, WorkItemStatus.Done, TestProjects.Manager);
        // Reopening is not completing: the rule looks only at the new status.
        var reopened = await SetStatusAsync(projectId, itemId, WorkItemStatus.Todo, TestProjects.Developer);

        Assert.NotNull(done.CompletedAt);
        Assert.Equal(WorkItemStatus.Todo, reopened.Status);
        Assert.Null(reopened.CompletedAt);
    }

    [Fact]
    public async Task Update_ApprovalItemStraightFromBacklogToDone_IsForbiddenToo()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var itemId = await TestWorkItems.CreateAsync(database, projectId, requiresApproval: true);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            SetStatusAsync(projectId, itemId, WorkItemStatus.Done, TestProjects.Developer));

        Assert.Equal(WorkItemStatus.Backlog, (await GetAsync(projectId, itemId)).Status);
    }

    [Fact]
    public async Task Update_ApprovalItemToCanceled_DoesNotNeedApproval()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var itemId = await TestWorkItems.CreateAsync(database, projectId, requiresApproval: true);

        var canceled = await SetStatusAsync(projectId, itemId, WorkItemStatus.Canceled, TestProjects.Developer);

        Assert.Equal(WorkItemStatus.Canceled, canceled.Status);
        Assert.NotNull(canceled.CanceledAt);
        Assert.Null(canceled.CompletedAt);
    }

    [Fact]
    public async Task Bulk_ApprovalItemWithoutApproval_IsSkippedWithTheReasonNotThrown()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var plain = await TestWorkItems.CreateAsync(database, projectId);
        var approval = await TestWorkItems.CreateAsync(database, projectId, requiresApproval: true);

        var result = await BulkAsync(projectId,
            new BulkWorkItemsDto { WorkItemIds = [plain, approval], Status = WorkItemStatus.Done }, TestProjects.Developer);

        Assert.Equal(["GRV-001"], result.Updated);
        var skipped = Assert.Single(result.Skipped);
        Assert.Equal("GRV-002", skipped.Code);
        // The permission's name changes in B9, so only the start of the PermissionMessages text is checked.
        Assert.StartsWith("Bu görevi tamamlamak için «", skipped.Reason);
        Assert.Equal(WorkItemStatus.Backlog, (await GetAsync(projectId, approval)).Status);
    }

    // ---- 3.1: the waiting rule at its limits ----

    [Theory]
    [InlineData(WorkItemStatus.Todo)]
    [InlineData(WorkItemStatus.Backlog)]
    public async Task Update_WaitingItem_MovesFreelyBetweenBacklogAndTodo(WorkItemStatus from)
    {
        var projectId = await TestProjects.CreateAsync(database);
        var awaited = await TestWorkItems.CreateAsync(database, projectId);
        var waiting = await TestWorkItems.CreateAsync(database, projectId, status: from);
        await TestWorkItems.LinkAsync(database, waiting, awaited);

        var to = from == WorkItemStatus.Todo ? WorkItemStatus.Backlog : WorkItemStatus.Todo;
        var moved = await SetStatusAsync(projectId, waiting, to, TestProjects.Developer);

        Assert.Equal(to, moved.Status);
        Assert.True(moved.IsBlocked);
    }

    [Theory]
    [InlineData(WorkItemStatus.InProgress)]
    [InlineData(WorkItemStatus.InReview)]
    [InlineData(WorkItemStatus.Done)]
    public async Task Update_WaitingItemToAStartedOrFinishedStatus_IsRefusedWhileTheAwaitedOneIsOpen(WorkItemStatus to)
    {
        var projectId = await TestProjects.CreateAsync(database);
        var awaited = await TestWorkItems.CreateAsync(database, projectId, "Kapsam onaylanır", WorkItemStatus.InReview);
        var waiting = await TestWorkItems.CreateAsync(database, projectId);
        await TestWorkItems.LinkAsync(database, waiting, awaited);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            SetStatusAsync(projectId, waiting, to, TestProjects.Developer));

        Assert.Equal("Bu görev başlamadan önce şu görevler bitmeli: GRV-001 Kapsam onaylanır", error.Message);
    }

    [Theory]
    [InlineData(WorkItemStatus.Done)]
    [InlineData(WorkItemStatus.Canceled)]
    [InlineData(WorkItemStatus.Duplicate)]
    public async Task Update_AwaitedItemFinishedInAnyWay_LetsTheWaitingItemStart(WorkItemStatus finished)
    {
        var projectId = await TestProjects.CreateAsync(database);
        var awaited = await TestWorkItems.CreateAsync(database, projectId, status: finished);
        var waiting = await TestWorkItems.CreateAsync(database, projectId);
        await TestWorkItems.LinkAsync(database, waiting, awaited);

        var started = await SetStatusAsync(projectId, waiting, WorkItemStatus.InProgress, TestProjects.Developer);

        Assert.Equal(WorkItemStatus.InProgress, started.Status);
        Assert.False(started.IsBlocked);
    }

    [Fact]
    public async Task Update_AwaitedItemReopenedLater_LeavesTheStartedItemAsItIs()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var awaited = await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.Done);
        var waiting = await TestWorkItems.CreateAsync(database, projectId);
        await TestWorkItems.LinkAsync(database, waiting, awaited);
        await SetStatusAsync(projectId, waiting, WorkItemStatus.InProgress, TestProjects.Developer);

        await SetStatusAsync(projectId, awaited, WorkItemStatus.Todo, TestProjects.Developer);

        var item = await GetAsync(projectId, waiting);
        Assert.Equal(WorkItemStatus.InProgress, item.Status);
        // It is shown as blocked again, but nothing was undone.
        Assert.True(item.IsBlocked);
    }

    [Fact]
    public async Task Get_ReturnsBothSidesOfTheLinks()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var first = await TestWorkItems.CreateAsync(database, projectId, "Talep alınır");
        var second = await TestWorkItems.CreateAsync(database, projectId, "Kapsam yazılır");
        var third = await TestWorkItems.CreateAsync(database, projectId, "Kapsam onaylanır");
        await TestWorkItems.LinkAsync(database, second, first);
        await TestWorkItems.LinkAsync(database, third, second);

        var middle = await GetAsync(projectId, second);
        var start = await GetAsync(projectId, first);

        Assert.Equal(["GRV-001"], middle.WaitsFor.Select(l => l.Code));
        Assert.Equal(["GRV-003"], middle.WaitedBy.Select(l => l.Code));
        Assert.True(middle.IsBlocked);
        Assert.Empty(start.WaitsFor);
        Assert.False(start.IsBlocked);
    }

    [Fact]
    public async Task AddWaitsFor_IndirectLoopAndSameLinkTwice_AreRefused()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var a = await TestWorkItems.CreateAsync(database, projectId);
        var b = await TestWorkItems.CreateAsync(database, projectId);
        var c = await TestWorkItems.CreateAsync(database, projectId);
        await TestWorkItems.LinkAsync(database, b, a);
        await TestWorkItems.LinkAsync(database, c, b);

        Task Link(int item, int waitsFor) => AsAsync(TestProjects.ProjectManager, async s =>
        {
            await s.AddWaitsForAsync(projectId, item, new AddWaitsForDto { WaitsForId = waitsFor }, CancellationToken.None);
            return true;
        });

        // a → c would close a → c → b → a.
        await Assert.ThrowsAsync<BusinessRuleException>(() => Link(a, c));
        await Assert.ThrowsAsync<BusinessRuleException>(() => Link(b, a));

        Assert.Empty((await GetAsync(projectId, a)).WaitsFor);
        Assert.Single((await GetAsync(projectId, b)).WaitsFor);
    }

    // ---- 3.6: bulk changes ----

    [Fact]
    public async Task Bulk_MilestoneZeroAndClearDueDate_TakeTheItemsOutOfTheirMilestoneAndDropTheDate()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var milestoneId = await TestWorkItems.CreateMilestoneAsync(database, projectId);
        var itemId = await TestWorkItems.CreateAsync(database, projectId, milestoneId: milestoneId);
        await BulkAsync(projectId, new BulkWorkItemsDto { WorkItemIds = [itemId], DueDate = new DateOnly(2026, 12, 20) });

        var result = await BulkAsync(projectId,
            new BulkWorkItemsDto { WorkItemIds = [itemId], MilestoneId = 0, ClearDueDate = true });

        var item = await GetAsync(projectId, itemId);
        Assert.Equal(["GRV-001"], result.Updated);
        Assert.Equal((null, null), (item.MilestoneId, item.DueDate));
    }

    [Fact]
    public async Task Bulk_FieldsLeftOut_AreNotChanged()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var milestoneId = await TestWorkItems.CreateMilestoneAsync(database, projectId);
        var itemId = await TestWorkItems.CreateAsync(database, projectId, milestoneId: milestoneId);
        await BulkAsync(projectId, new BulkWorkItemsDto
        {
            WorkItemIds = [itemId], DueDate = new DateOnly(2026, 12, 20), Priority = WorkItemPriority.High,
        });

        await BulkAsync(projectId, new BulkWorkItemsDto { WorkItemIds = [itemId], Status = WorkItemStatus.Todo });

        var item = await GetAsync(projectId, itemId);
        Assert.Equal((WorkItemStatus.Todo, WorkItemPriority.High, milestoneId, new DateOnly(2026, 12, 20)),
            (item.Status, item.Priority, item.MilestoneId!.Value, item.DueDate!.Value));
    }

    [Fact]
    public async Task Bulk_InactiveMilestone_IsAFieldErrorAndNoItemChanges()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var inactive = await TestWorkItems.CreateMilestoneAsync(database, projectId, isActive: false);
        var itemId = await TestWorkItems.CreateAsync(database, projectId);

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => BulkAsync(projectId,
            new BulkWorkItemsDto { WorkItemIds = [itemId], MilestoneId = inactive, Status = WorkItemStatus.Todo }));

        Assert.Equal(["Pasif aşamaya görev eklenemez."], error.Errors["milestoneId"]);
        Assert.Equal(WorkItemStatus.Backlog, (await GetAsync(projectId, itemId)).Status);
    }

    // ---- 4.2: list filters ----

    [Fact]
    public async Task List_FiltersByLabelAssigneeAndText()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var can = await TestProjects.UserIdAsync(database, TestProjects.Developer);
        var labelId = await TestWorkItems.CreateLabelAsync(database);
        var labeled = await TestWorkItems.CreateAsync(database, projectId, "Ödeme ekranı");
        await TestWorkItems.CreateAsync(database, projectId, "Raporlar", assigneeIds: [can]);
        await TestWorkItems.CreateAsync(database, projectId, "Ödeme servisi");
        await BulkAsync(projectId, new BulkWorkItemsDto { WorkItemIds = [labeled], AddLabelIds = [labelId] });

        var byLabel = await ListAsync(projectId, new WorkItemFilter { LabelId = labelId });
        var byAssignee = await ListAsync(projectId, new WorkItemFilter { AssigneeId = can });
        var byTitle = await ListAsync(projectId, new WorkItemFilter { Q = "ödeme" });
        var byCode = await ListAsync(projectId, new WorkItemFilter { Q = "GRV-002" });

        Assert.Equal(["GRV-001"], byLabel.Items.Select(i => i.Code));
        Assert.Equal(["GRV-002"], byAssignee.Items.Select(i => i.Code));
        Assert.Equal(["GRV-001", "GRV-003"], byTitle.Items.Select(i => i.Code));
        Assert.Equal(["GRV-002"], byCode.Items.Select(i => i.Code));
    }

    [Fact]
    public async Task List_PagesKeepTheTotalCount()
    {
        var projectId = await TestProjects.CreateAsync(database);
        for (var i = 0; i < 3; i++)
        {
            await TestWorkItems.CreateAsync(database, projectId);
        }

        var page = await AsAsync(TestProjects.Analyst, s =>
            s.ListAsync(projectId, new WorkItemFilter(), new PageRequest { Page = 2, PageSize = 2 }, CancellationToken.None));

        Assert.Equal(3, page.TotalCount);
        Assert.Equal(["GRV-003"], page.Items.Select(i => i.Code));
    }

    // ---- 4.1: milestones ----

    [Fact]
    public async Task DeactivateMilestone_ItemsStayInIt_AndTheMilestoneMovesToTheEnd()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var first = await TestWorkItems.CreateMilestoneAsync(database, projectId, "Analiz");
        await TestWorkItems.CreateMilestoneAsync(database, projectId, "Geliştirme");
        var itemId = await TestWorkItems.CreateAsync(database, projectId, milestoneId: first);

        var milestones = await AsMilestonesAsync(TestProjects.ProjectManager, async s =>
        {
            await s.DeactivateAsync(projectId, first, CancellationToken.None);
            return await s.ListAsync(projectId, CancellationToken.None);
        });

        Assert.Equal(["Geliştirme", "Analiz"], milestones.Select(m => m.Name));
        Assert.False(milestones[1].IsActive);
        Assert.Equal(1, milestones[1].Counts.Waiting);
        Assert.Equal(first, (await GetAsync(projectId, itemId)).MilestoneId);
    }

    [Fact]
    public async Task ActivateMilestone_ComesBackAtTheEndOfTheActiveOnes()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var first = await TestWorkItems.CreateMilestoneAsync(database, projectId, "Analiz");
        await TestWorkItems.CreateMilestoneAsync(database, projectId, "Geliştirme");

        var milestones = await AsMilestonesAsync(TestProjects.ProjectManager, async s =>
        {
            await s.DeactivateAsync(projectId, first, CancellationToken.None);
            await s.ActivateAsync(projectId, first, CancellationToken.None);
            return await s.ListAsync(projectId, CancellationToken.None);
        });

        Assert.Equal(["Geliştirme", "Analiz"], milestones.Select(m => m.Name));
        Assert.All(milestones, m => Assert.True(m.IsActive));
    }

    [Fact]
    public async Task UpdateMilestone_WithoutProjectManagement_IsForbiddenAndNothingChanges()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var milestoneId = await TestWorkItems.CreateMilestoneAsync(database, projectId, "Analiz");

        await Assert.ThrowsAsync<ForbiddenException>(() => AsMilestonesAsync(TestProjects.Analyst,
            s => s.UpdateAsync(projectId, milestoneId, new SaveMilestoneDto { Name = "Değişti" }, CancellationToken.None)));
        await Assert.ThrowsAsync<ForbiddenException>(() => AsMilestonesAsync(TestProjects.Analyst, async s =>
        {
            await s.DeactivateAsync(projectId, milestoneId, CancellationToken.None);
            return true;
        }));

        var milestone = Assert.Single(await AsMilestonesAsync(TestProjects.Analyst, s => s.ListAsync(projectId, CancellationToken.None)));
        Assert.Equal(("Analiz", true), (milestone.Name, milestone.IsActive));
    }
}
