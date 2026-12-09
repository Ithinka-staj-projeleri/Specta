using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Integrations;
using Isdlc.Application.Integrations.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Domain.Integrations;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;

namespace Isdlc.Application.Tests.Integrations;

/// <summary>
/// Specta → Azure DevOps (I3): linking a project, marking changed work items and sending them. Each test opens its own
/// company with its own connection; Azure is the in-memory fake. Expectations: docs/azure-devops.md → 4, 5, 6.2, 6.3, 7.
/// </summary>
[Collection("Database")]
public class AzureDevOpsSyncTests(DatabaseFixture database)
{
    private static SaveAzureDevOpsProjectLinkDto LinkTo(
        Guid azureProjectId, string type, bool sendExisting = false, string? areaPath = null) =>
        new() { AzureProjectId = azureProjectId, WorkItemType = type, SendExistingItems = sendExisting, AreaPath = areaPath };

    // ---- Marking changes (AzureDevOpsChangeInterceptor) ----

    [Fact]
    public async Task CreateWorkItem_LinkedProject_GetsAPendingLink()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();

        var itemId = await company.CreateWorkItemAsync();

        var link = await company.WorkItemLinkAsync(itemId);
        Assert.NotNull(link);
        Assert.Equal(FakeAzureDevOpsClient.AgileProjectId, link.AzureProjectId);
        Assert.Equal(AzureDevOpsSyncStatus.Pending, AzureDevOpsSyncRules.StatusOf(link, FakeAzureDevOpsClient.AgileProjectId));
        Assert.Equal(company.TenantId, link.TenantId);
    }

    [Fact]
    public async Task CreateWorkItem_ProjectNotLinked_GetsNoLink()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);

        var itemId = await company.CreateWorkItemAsync();

        Assert.Null(await company.WorkItemLinkAsync(itemId));
    }

    [Fact]
    public async Task CreateWorkItem_LinkRemoved_GetsNoLink()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        await company.ProjectsAsync(s => s.RemoveLinkAsync(company.ProjectId, CancellationToken.None));

        var itemId = await company.CreateWorkItemAsync();

        Assert.Null(await company.WorkItemLinkAsync(itemId));
    }

    [Fact]
    public async Task ChangeWorkItem_SynchronizedFields_MarkTheLinkPending()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        var itemId = await company.CreateWorkItemAsync();
        await company.PushAsync();
        var start = (await company.WorkItemLinkAsync(itemId))!.ChangeCount;

        await company.ChangeWorkItemAsync(itemId, w => w.Title = "Yeni başlık");
        await company.ChangeWorkItemAsync(itemId, w => w.Status = WorkItemStatus.InProgress);
        await company.ChangeWorkItemAsync(itemId, w => w.Priority = WorkItemPriority.High);
        await company.ChangeWorkItemAsync(itemId, w => w.Assignees.Add(
            new WorkItemAssignee { ProjectId = company.ProjectId, UserId = company.Member.Id }));
        await company.RemoveAssigneesAsync(itemId);

        Assert.Equal(start + 5, (await company.WorkItemLinkAsync(itemId))!.ChangeCount);
    }

    [Fact]
    public async Task ChangeWorkItem_OtherFields_DoNotMarkTheLink()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        var itemId = await company.CreateWorkItemAsync();
        await company.PushAsync();

        await company.ChangeWorkItemAsync(itemId, w =>
        {
            w.Description = "Açıklama yalnızca açılırken gider.";
            w.DueDate = new DateOnly(2027, 1, 15);
            w.SortOrder = 9;
        });

        var link = (await company.WorkItemLinkAsync(itemId))!;
        Assert.Equal(AzureDevOpsSyncStatus.Synced, AzureDevOpsSyncRules.StatusOf(link, FakeAzureDevOpsClient.AgileProjectId));
    }

    // ---- Linking a project ----

    [Fact]
    public async Task SaveLink_ProjectManagement_LinksWithAzuresNames()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);

        var link = await company.ProjectsAsync(s => s.SaveLinkAsync(
            company.ProjectId, LinkTo(FakeAzureDevOpsClient.AgileProjectId, "user story", areaPath: " Ekip\\Analiz "),
            CancellationToken.None));

        Assert.True(link.Available);
        Assert.True(link.Linked);
        Assert.Equal("Agile Proje", link.AzureProjectName);
        Assert.Equal("User Story", link.WorkItemType);
        Assert.Equal("Ekip\\Analiz", link.AreaPath);
        Assert.Equal(0, link.Pending);
    }

    [Fact]
    public async Task SaveLink_WithoutProjectManagement_Forbidden()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);

        var error = await Assert.ThrowsAsync<ForbiddenException>(() => company.ProjectsAsync(
            s => s.SaveLinkAsync(company.ProjectId, LinkTo(FakeAzureDevOpsClient.AgileProjectId, "User Story"), CancellationToken.None),
            company.MemberUser));
        await Assert.ThrowsAsync<ForbiddenException>(() => company.ProjectsAsync(
            s => s.ListAzureProjectsAsync(CancellationToken.None), company.MemberUser));

        Assert.Contains("Proje Yönetimi", error.Message);
    }

    [Fact]
    public async Task SaveLink_UnknownAzureProjectOrType_IsRefusedOnTheField()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);

        var project = await Assert.ThrowsAsync<FieldValidationException>(() => company.ProjectsAsync(
            s => s.SaveLinkAsync(company.ProjectId, LinkTo(Guid.NewGuid(), "Task"), CancellationToken.None)));
        var type = await Assert.ThrowsAsync<FieldValidationException>(() => company.ProjectsAsync(
            s => s.SaveLinkAsync(company.ProjectId, LinkTo(FakeAzureDevOpsClient.BasicProjectId, "Bug"), CancellationToken.None)));

        Assert.Equal([AzureDevOpsSyncRules.AzureProjectNotFound], project.Errors["azureProjectId"]);
        Assert.Equal([AzureDevOpsSyncRules.WorkItemTypeNotFound], type.Errors["workItemType"]);
    }

    [Fact]
    public async Task SaveLink_NoConnection_IsRefused()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database, connected: false);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => company.ProjectsAsync(
            s => s.SaveLinkAsync(company.ProjectId, LinkTo(FakeAzureDevOpsClient.AgileProjectId, "User Story"), CancellationToken.None)));
        var link = await company.ProjectsAsync(s => s.GetLinkAsync(company.ProjectId, CancellationToken.None));

        Assert.Equal(AzureDevOpsSyncRules.NoConnection, error.Message);
        Assert.False(link.Available);
        Assert.False(link.Linked);
    }

    [Fact]
    public async Task SaveLink_OtherAzureProjectWhileLinked_MustRemoveFirst()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync(agile: true);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => company.ProjectsAsync(
            s => s.SaveLinkAsync(company.ProjectId, LinkTo(FakeAzureDevOpsClient.BasicProjectId, "Task"), CancellationToken.None)));

        Assert.Equal(AzureDevOpsSyncRules.ChangeLinkFirst, error.Message);
    }

    [Fact]
    public async Task SaveLink_ProjectTakesNoRecords_Conflict()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.SetProjectStatusAsync(ProjectStatus.Closed);

        await Assert.ThrowsAsync<ConflictException>(() => company.ProjectsAsync(
            s => s.SaveLinkAsync(company.ProjectId, LinkTo(FakeAzureDevOpsClient.AgileProjectId, "User Story"), CancellationToken.None)));
    }

    [Fact]
    public async Task SaveLink_SendExistingItems_MarksOpenItemsOnly()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        var open = await company.CreateWorkItemAsync("Açık");
        var done = await company.CreateWorkItemAsync("Bitti", WorkItemStatus.Done);
        var canceled = await company.CreateWorkItemAsync("İptal", WorkItemStatus.Canceled);
        var duplicate = await company.CreateWorkItemAsync("Mükerrer", WorkItemStatus.Duplicate);

        var link = await company.ProjectsAsync(s => s.SaveLinkAsync(
            company.ProjectId, LinkTo(FakeAzureDevOpsClient.AgileProjectId, "User Story", sendExisting: true),
            CancellationToken.None));

        Assert.Equal(2, link.Pending);
        Assert.NotNull(await company.WorkItemLinkAsync(open));
        Assert.NotNull(await company.WorkItemLinkAsync(done));
        Assert.Null(await company.WorkItemLinkAsync(canceled));
        Assert.Null(await company.WorkItemLinkAsync(duplicate));
    }

    // ---- Sending ----

    [Fact]
    public async Task Push_NewItem_OpensItInAzureWithItsFields()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync(agile: true);
        var itemId = await company.CreateWorkItemAsync(assigneeIds: [company.Member.Id]);
        await company.ChangeWorkItemAsync(itemId, w =>
        {
            w.Description = "Satır 1\n<b>Satır 2</b>";
            w.Priority = WorkItemPriority.Urgent;
        });

        var summary = await company.PushAsync();

        Assert.Equal(new AzureDevOpsPushSummary(1, 0), summary);
        var link = (await company.WorkItemLinkAsync(itemId))!;
        var stored = company.Azure.Items[link.ExternalId!.Value];
        Assert.Equal(FakeAzureDevOpsClient.AgileProjectId, stored.ProjectId);
        Assert.Equal("User Story", stored.Type);
        Assert.Equal("Kapsam onaylanır", stored.Fields.Title);
        Assert.Equal("New", stored.Fields.State);
        Assert.Equal(1, stored.Fields.Priority);
        Assert.Equal(company.Member.Email, stored.Fields.AssignedTo);
        Assert.Equal("Satır 1<br>&lt;b&gt;Satır 2&lt;/b&gt;", stored.Fields.DescriptionHtml);
        Assert.Equal(AzureDevOpsSyncRules.Tag, stored.Fields.Tags);

        Assert.Equal(AzureDevOpsSyncStatus.Synced, AzureDevOpsSyncRules.StatusOf(link, FakeAzureDevOpsClient.AgileProjectId));
        Assert.Equal("New", link.ExternalState);
        Assert.NotNull(link.ExternalUrl);
        Assert.NotNull(link.LastSyncedAt);
    }

    [Fact]
    public async Task Push_ChangedItem_UpdatesTheSameAzureItem()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync(agile: false);
        var itemId = await company.CreateWorkItemAsync();
        await company.PushAsync();
        var externalId = (await company.WorkItemLinkAsync(itemId))!.ExternalId;

        await company.ChangeWorkItemAsync(itemId, w =>
        {
            w.Title = "Kapsam onaylandı";
            w.Status = WorkItemStatus.InReview;
            w.Priority = WorkItemPriority.High;
        });
        await company.PushAsync();

        var link = (await company.WorkItemLinkAsync(itemId))!;
        Assert.Equal(externalId, link.ExternalId);
        Assert.Single(company.Azure.Items);
        var (updatedId, fields) = Assert.Single(company.Azure.Updates);
        Assert.Equal(externalId, updatedId);
        Assert.Equal("Kapsam onaylandı", fields.Title);
        // Basic has no Resolved state and no priority field.
        Assert.Equal("Doing", fields.State);
        Assert.Null(fields.Priority);
        Assert.Equal(AzureDevOpsSyncStatus.Synced, AzureDevOpsSyncRules.StatusOf(link, FakeAzureDevOpsClient.BasicProjectId));
    }

    [Fact]
    public async Task Push_NothingPending_CallsNothing()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        await company.CreateWorkItemAsync();
        await company.PushAsync();
        var calls = company.Azure.Calls;

        var summary = await company.PushAsync();

        Assert.Equal(new AzureDevOpsPushSummary(0, 0), summary);
        Assert.Equal(calls, company.Azure.Calls);
    }

    [Fact]
    public async Task Push_AssigneeUnknownInAzure_SendsTheItemWithoutAssignee()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        var itemId = await company.CreateWorkItemAsync(assigneeIds: [company.Member.Id]);
        company.Azure.UnknownPeople.Add(company.Member.Email);

        await company.PushAsync();

        var link = (await company.WorkItemLinkAsync(itemId))!;
        Assert.Null(company.Azure.Items[link.ExternalId!.Value].Fields.AssignedTo);
        Assert.Null(link.LastError);
    }

    [Fact]
    public async Task Push_TokenRefused_StopsTheCompanyUntilTheConnectionIsSaved()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        var itemId = await company.CreateWorkItemAsync();
        company.Azure.FailWith = AzureDevOpsOutcome.Unauthorized;

        var first = await company.PushAsync();
        company.Azure.FailWith = null;
        var calls = company.Azure.Calls;
        var second = await company.PushAsync();

        Assert.Equal(AzureDevOpsSyncRules.TokenExpired, first.Blocked);
        Assert.Equal(AzureDevOpsSyncRules.TokenExpired, second.Blocked);
        Assert.Equal(calls, company.Azure.Calls);
        Assert.Equal(AzureDevOpsSyncRules.TokenExpired, (await company.ConnectionAsync()).LastError);
        Assert.Null((await company.WorkItemLinkAsync(itemId))!.ExternalId);

        var sync = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            company.ProjectsAsync(s => s.SyncAsync(company.ProjectId, CancellationToken.None)));
        Assert.Equal(AzureDevOpsSyncRules.TokenExpired, sync.Message);
    }

    [Fact]
    public async Task Push_AzureDownWhileWriting_GivesUpAfterFiveAttempts()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        var itemId = await company.CreateWorkItemAsync();
        company.Azure.FailWritesWith = AzureDevOpsOutcome.Unavailable;

        for (var attempt = 1; attempt < AzureDevOpsWorkItemLink.MaxAttempts; attempt++)
        {
            await company.PushAsync();
        }

        var waiting = (await company.WorkItemLinkAsync(itemId))!;
        var last = await company.PushAsync();
        var given = (await company.WorkItemLinkAsync(itemId))!;

        Assert.Equal(AzureDevOpsWorkItemLink.MaxAttempts - 1, waiting.Attempts);
        Assert.False(waiting.IsFailed);
        Assert.Equal(AzureDevOpsRules.Unavailable, waiting.LastError);
        Assert.Equal(new AzureDevOpsPushSummary(0, 1), last);
        Assert.True(given.IsFailed);
        Assert.Equal(AzureDevOpsSyncStatus.Failed, AzureDevOpsSyncRules.StatusOf(given, FakeAzureDevOpsClient.AgileProjectId));
    }

    [Fact]
    public async Task Push_AzureNotAnswering_StopsTheRunWithoutCountingAnAttempt()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        var itemId = await company.CreateWorkItemAsync();
        company.Azure.FailWith = AzureDevOpsOutcome.Unavailable;

        var summary = await company.PushAsync();

        var link = (await company.WorkItemLinkAsync(itemId))!;
        Assert.Equal(new AzureDevOpsPushSummary(0, 0), summary);
        Assert.Equal(0, link.Attempts);
        Assert.Equal(AzureDevOpsSyncStatus.Pending, AzureDevOpsSyncRules.StatusOf(link, FakeAzureDevOpsClient.AgileProjectId));
    }

    [Fact]
    public async Task Push_ItemDeletedInAzure_FailsAndSendingAgainOpensANewOne()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        var itemId = await company.CreateWorkItemAsync();
        await company.PushAsync();
        var oldId = (await company.WorkItemLinkAsync(itemId))!.ExternalId!.Value;
        company.Azure.Items.Remove(oldId);

        await company.ChangeWorkItemAsync(itemId, w => w.Title = "Değişti");
        await company.PushAsync();
        var failed = (await company.WorkItemLinkAsync(itemId))!;
        var sent = await company.ProjectsAsync(
            s => s.SendWorkItemAsync(company.ProjectId, itemId, CancellationToken.None), company.MemberUser);

        Assert.True(failed.IsFailed);
        Assert.Null(failed.ExternalId);
        Assert.Equal(AzureDevOpsSyncRules.ItemNotFound, failed.LastError);
        Assert.Equal(AzureDevOpsSyncStatus.Synced, sent.Status);
        Assert.NotEqual(oldId, sent.ExternalId);
        Assert.Equal("Değişti", company.Azure.Items[sent.ExternalId!.Value].Fields.Title);
    }

    [Fact]
    public async Task Push_AzureRejectsTheItem_FailsWithAzuresReason()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        var itemId = await company.CreateWorkItemAsync();
        company.Azure.FailWritesWith = AzureDevOpsOutcome.Rejected;

        var result = await company.ProjectsAsync(s => s.SyncAsync(company.ProjectId, CancellationToken.None));

        var link = (await company.WorkItemLinkAsync(itemId))!;
        Assert.Equal(new AzureDevOpsSyncResultDto(0, 0, 1), result);
        Assert.True(link.IsFailed);
        Assert.Equal(AzureDevOpsSyncRules.Rejected("sahte hata"), link.LastError);
    }

    [Fact]
    public async Task Push_WorkItemTypeGoneInAzure_FailsTheItem()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        // The type was deleted in Azure after the project was linked.
        await company.LinkAsync(agile: true, workItemType: "Silinmiş Tür");
        var itemId = await company.CreateWorkItemAsync();

        var summary = await company.PushAsync();

        var link = (await company.WorkItemLinkAsync(itemId))!;
        Assert.Equal(new AzureDevOpsPushSummary(0, 1), summary);
        Assert.True(link.IsFailed);
        Assert.Equal(AzureDevOpsSyncRules.WorkItemTypeNotFound, link.LastError);
        Assert.Empty(company.Azure.Items);
    }

    [Fact]
    public async Task RemoveLink_ItemsArePausedAndNotSent()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        var itemId = await company.CreateWorkItemAsync();

        await company.ProjectsAsync(s => s.RemoveLinkAsync(company.ProjectId, CancellationToken.None));
        var summary = await company.PushAsync();
        var links = await company.ProjectsAsync(s => s.ListWorkItemLinksAsync(company.ProjectId, CancellationToken.None));

        Assert.Equal(new AzureDevOpsPushSummary(0, 0), summary);
        Assert.Empty(company.Azure.Items);
        Assert.Equal(AzureDevOpsSyncStatus.Paused, Assert.Single(links, l => l.WorkItemId == itemId).Status);
    }

    [Fact]
    public async Task SyncAndSend_AnyoneInTheCompany_Allowed()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        await company.CreateWorkItemAsync();
        var other = await company.CreateWorkItemAsync("İkinci");

        var synced = await company.ProjectsAsync(s => s.SyncAsync(company.ProjectId, CancellationToken.None), company.MemberUser);
        var sent = await company.ProjectsAsync(
            s => s.SendWorkItemAsync(company.ProjectId, other, CancellationToken.None), company.MemberUser);
        var link = await company.ProjectsAsync(s => s.GetLinkAsync(company.ProjectId, CancellationToken.None), company.MemberUser);

        Assert.Equal(new AzureDevOpsSyncResultDto(2, 0, 0), synced);
        Assert.Equal(AzureDevOpsSyncStatus.Synced, sent.Status);
        Assert.Equal(2, link.Synced);
        Assert.Equal(0, link.Pending);
    }

    [Fact]
    public async Task SendWorkItem_ProjectNotLinked_IsRefused()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        var itemId = await company.CreateWorkItemAsync();

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            company.ProjectsAsync(s => s.SendWorkItemAsync(company.ProjectId, itemId, CancellationToken.None)));

        Assert.Equal(AzureDevOpsSyncRules.NotLinked, error.Message);
    }

    [Fact]
    public async Task SendWorkItem_ItemOfAnotherProject_NotFound()
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync();
        var otherProject = await TestProjects.CreateAsync(database, tenantId: company.TenantId);
        var otherItem = await TestWorkItems.CreateAsync(database, otherProject, tenantId: company.TenantId);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            company.ProjectsAsync(s => s.SendWorkItemAsync(company.ProjectId, otherItem, CancellationToken.None)));
    }
}
