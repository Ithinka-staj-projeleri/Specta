using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Requirements;
using Isdlc.Application.Requirements.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.WorkItems;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Requirements;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.WorkItems;

/// <summary>
/// A work item done for a requirement (WorkItem.RequirementId; Azure DevOps: a Task under a User Story) and the
/// requirement's progress. Every test creates its own project. Expectations: docs/work-items.md → Gereksinime bağlı görevler.
/// </summary>
[Collection("Database")]
public class WorkItemRequirementTests(DatabaseFixture database)
{
    private static readonly PageRequest FirstPage = new() { Page = 1, PageSize = 100 };

    private async Task<T> WorkItemsAsync<T>(Func<IWorkItemService, Task<T>> action)
    {
        var userId = await TestProjects.UserIdAsync(database, TestProjects.Developer);
        await using var scope = database.CreateScope();
        var service = new WorkItemService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(userId),
            new RecordingNotificationService(),
            TimeProvider.System);
        return await action(service);
    }

    private async Task<T> RequirementsAsync<T>(Func<IRequirementService, Task<T>> action)
    {
        var userId = await TestProjects.UserIdAsync(database, TestProjects.Developer);
        await using var scope = database.CreateScope();
        var service = new RequirementService(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(userId));
        return await action(service);
    }

    private Task<RequirementDto> NewRequirementAsync(int projectId, string title = "Bayi puanını panelde görebilmeli") =>
        RequirementsAsync(s => s.CreateAsync(
            projectId,
            new CreateRequirementDto { Title = title, Priority = RequirementPriority.MustHave },
            CancellationToken.None));

    private Task<WorkItemDto> NewItemAsync(int projectId, string title, int? requirementId) =>
        WorkItemsAsync(s => s.CreateAsync(
            projectId, new SaveWorkItemDto { Title = title, RequirementId = requirementId }, CancellationToken.None));

    private Task<RequirementDto> GetRequirementAsync(int projectId, int requirementId) =>
        RequirementsAsync(s => s.GetAsync(projectId, requirementId, CancellationToken.None));

    private async Task SetItemStatusAsync(int workItemId, WorkItemStatus status)
    {
        await using var scope = database.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IApplicationDbContext>().WorkItems
            .Where(w => w.Id == workItemId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.Status, status));
    }

    [Fact]
    public async Task Create_WithRequirement_ShowsItOnTheItemAndTheItemUnderTheRequirement()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await NewRequirementAsync(projectId);

        var item = await NewItemAsync(projectId, "Puan tablosunu oluştur", requirement.Id);

        Assert.Equal(new WorkItemRequirementDto(requirement.Id, requirement.Code, requirement.Title), item.Requirement);
        var listed = await WorkItemsAsync(s => s.ListAsync(projectId, new WorkItemFilter(), FirstPage, CancellationToken.None));
        Assert.Equal(requirement.Code, Assert.Single(listed.Items).Requirement?.Code);
        var withItems = await GetRequirementAsync(projectId, requirement.Id);
        Assert.Equal([item.Code], withItems.WorkItems.Select(w => w.Code));
    }

    [Fact]
    public async Task Progress_CountsDoneItems_AndLeavesOutCanceledAndDuplicate()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await NewRequirementAsync(projectId);
        var done = await NewItemAsync(projectId, "Puan tablosunu oluştur", requirement.Id);
        await NewItemAsync(projectId, "Puan hesaplama servisi", requirement.Id);
        var canceled = await NewItemAsync(projectId, "Eski panel düzeltmesi", requirement.Id);
        var duplicate = await NewItemAsync(projectId, "Puan tablosu (tekrar)", requirement.Id);
        await NewItemAsync(projectId, "Başka bir iş", null);
        await SetItemStatusAsync(done.Id, WorkItemStatus.Done);
        await SetItemStatusAsync(canceled.Id, WorkItemStatus.Canceled);
        await SetItemStatusAsync(duplicate.Id, WorkItemStatus.Duplicate);

        var detail = await GetRequirementAsync(projectId, requirement.Id);
        var list = await RequirementsAsync(s => s.ListAsync(projectId, new RequirementFilter(), FirstPage, CancellationToken.None));

        Assert.Equal(new RequirementProgressDto(2, 1), detail.Progress);
        Assert.Equal(4, detail.WorkItems.Count);
        Assert.Equal(new RequirementProgressDto(2, 1), Assert.Single(list.Items).Progress);
    }

    [Fact]
    public async Task Progress_RequirementWithoutItems_IsZero()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await NewRequirementAsync(projectId);

        Assert.Equal(new RequirementProgressDto(0, 0), (await GetRequirementAsync(projectId, requirement.Id)).Progress);
    }

    [Fact]
    public async Task Create_RequirementOfAnotherProject_IsAFieldError()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var otherProjectId = await TestProjects.CreateAsync(database);
        var other = await NewRequirementAsync(otherProjectId);

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => NewItemAsync(projectId, "Panel ekranı", other.Id));

        Assert.Equal([WorkItemService.RequirementNotFound], error.Errors["requirementId"]);
    }

    [Fact]
    public async Task Create_CancelledRequirement_IsAFieldError()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await NewRequirementAsync(projectId);
        await RequirementsAsync(s => s.UpdateStatusAsync(
            projectId, requirement.Id, new UpdateRequirementStatusDto { Status = RequirementStatus.Cancelled }, CancellationToken.None));

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => NewItemAsync(projectId, "Panel ekranı", requirement.Id));

        Assert.Equal([WorkItemService.CancelledRequirement], error.Errors["requirementId"]);
    }

    [Fact]
    public async Task Update_RequirementCancelledLater_StaysOnTheItem_AndCanBeRemoved()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await NewRequirementAsync(projectId);
        var item = await NewItemAsync(projectId, "Panel ekranı", requirement.Id);
        await RequirementsAsync(s => s.UpdateStatusAsync(
            projectId, requirement.Id, new UpdateRequirementStatusDto { Status = RequirementStatus.Cancelled }, CancellationToken.None));

        var kept = await WorkItemsAsync(s => s.UpdateAsync(
            projectId, item.Id, new SaveWorkItemDto { Title = "Panel ekranı v2", RequirementId = requirement.Id }, CancellationToken.None));
        var removed = await WorkItemsAsync(s => s.UpdateAsync(
            projectId, item.Id, new SaveWorkItemDto { Title = "Panel ekranı v2", RequirementId = null }, CancellationToken.None));

        Assert.Equal(requirement.Id, kept.Requirement?.Id);
        Assert.Null(removed.Requirement);
        Assert.Empty((await GetRequirementAsync(projectId, requirement.Id)).WorkItems);
    }

    [Fact]
    public async Task Bulk_Requirement_LinksEverySelectedItem_AndZeroTakesThemOff()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await NewRequirementAsync(projectId);
        var first = await NewItemAsync(projectId, "Puan tablosunu oluştur", null);
        var second = await NewItemAsync(projectId, "Puan hesaplama servisi", null);
        var untouched = await NewItemAsync(projectId, "Sunucu kurulumu", null);

        var linked = await WorkItemsAsync(s => s.BulkUpdateAsync(
            projectId, new BulkWorkItemsDto { WorkItemIds = [first.Id, second.Id], RequirementId = requirement.Id }, CancellationToken.None));
        var afterLink = await GetRequirementAsync(projectId, requirement.Id);

        await WorkItemsAsync(s => s.BulkUpdateAsync(
            projectId, new BulkWorkItemsDto { WorkItemIds = [first.Id], RequirementId = 0 }, CancellationToken.None));
        var afterRemove = await GetRequirementAsync(projectId, requirement.Id);

        Assert.Equal([first.Code, second.Code], linked.Updated);
        Assert.Equal([first.Code, second.Code], afterLink.WorkItems.Select(w => w.Code));
        Assert.Equal([second.Code], afterRemove.WorkItems.Select(w => w.Code));
        Assert.DoesNotContain(untouched.Code, afterLink.WorkItems.Select(w => w.Code));
    }

    [Fact]
    public async Task Bulk_OtherFieldsOnly_LeaveTheRequirement()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await NewRequirementAsync(projectId);
        var item = await NewItemAsync(projectId, "Panel ekranı", requirement.Id);

        await WorkItemsAsync(s => s.BulkUpdateAsync(
            projectId, new BulkWorkItemsDto { WorkItemIds = [item.Id], Priority = WorkItemPriority.High }, CancellationToken.None));

        Assert.Equal([item.Code], (await GetRequirementAsync(projectId, requirement.Id)).WorkItems.Select(w => w.Code));
    }

    [Fact]
    public async Task Bulk_CancelledRequirement_IsAFieldError_AndNothingChanges()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await NewRequirementAsync(projectId);
        var item = await NewItemAsync(projectId, "Panel ekranı", null);
        await RequirementsAsync(s => s.UpdateStatusAsync(
            projectId, requirement.Id, new UpdateRequirementStatusDto { Status = RequirementStatus.Cancelled }, CancellationToken.None));

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => WorkItemsAsync(s => s.BulkUpdateAsync(
            projectId, new BulkWorkItemsDto { WorkItemIds = [item.Id], RequirementId = requirement.Id }, CancellationToken.None)));

        Assert.Equal([WorkItemService.CancelledRequirement], error.Errors["requirementId"]);
        Assert.Empty((await GetRequirementAsync(projectId, requirement.Id)).WorkItems);
    }

    [Fact]
    public async Task RequirementList_WithoutWorkItems_KeepsTheOnesWithNoCountedItem()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var none = await NewRequirementAsync(projectId, "Görevi yok");
        var canceledOnly = await NewRequirementAsync(projectId, "Yalnızca iptal edilmiş görevi var");
        var planned = await NewRequirementAsync(projectId, "Görevi var");
        var canceled = await NewItemAsync(projectId, "İptal edilen iş", canceledOnly.Id);
        await SetItemStatusAsync(canceled.Id, WorkItemStatus.Canceled);
        await NewItemAsync(projectId, "Asıl iş", planned.Id);

        var result = await RequirementsAsync(s => s.ListAsync(
            projectId, new RequirementFilter { WithoutWorkItems = true }, FirstPage, CancellationToken.None));

        Assert.Equal([none.Code, canceledOnly.Code], result.Items.Select(r => r.Code));
    }

    [Fact]
    public async Task List_RequirementFilter_KeepsItsItems_AndZeroKeepsItemsWithoutOne()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await NewRequirementAsync(projectId);
        var linked = await NewItemAsync(projectId, "Puan hesaplama servisi", requirement.Id);
        var loose = await NewItemAsync(projectId, "Sunucu kurulumu", null);

        var forRequirement = await WorkItemsAsync(s => s.ListAsync(
            projectId, new WorkItemFilter { RequirementId = requirement.Id }, FirstPage, CancellationToken.None));
        var withoutOne = await WorkItemsAsync(s => s.ListAsync(
            projectId, new WorkItemFilter { RequirementId = 0 }, FirstPage, CancellationToken.None));

        Assert.Equal([linked.Id], forRequirement.Items.Select(i => i.Id));
        Assert.Equal([loose.Id], withoutOne.Items.Select(i => i.Id));
    }
}
