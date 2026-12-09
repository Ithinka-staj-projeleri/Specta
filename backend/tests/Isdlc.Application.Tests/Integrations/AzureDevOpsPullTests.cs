using Isdlc.Application.Integrations;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Integrations;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;

namespace Isdlc.Application.Tests.Integrations;

/// <summary>
/// Azure DevOps → Specta (I4): Azure's changes are written into the linked tasks under Specta's rules, are not sent back,
/// and the later change wins when both sides changed. Each test opens its own company; Azure is the in-memory fake.
/// Expectations: docs/azure-devops.md → 4, 4.1–4.3, 5.2 step 3.
/// </summary>
[Collection("Database")]
public class AzureDevOpsPullTests(DatabaseFixture database)
{
    private static async Task<AzureDevOpsTestCompany> LinkedCompanyAsync(DatabaseFixture database, bool agile = true)
    {
        var company = await AzureDevOpsTestCompany.OpenAsync(database);
        await company.LinkAsync(agile);
        return company;
    }

    [Fact]
    public async Task Pull_TitleChangedInAzure_WritesItAndDoesNotSendItBack()
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync();
        company.Azure.ChangeInAzure(externalId, f => f with { Title = "Azure'da değişti" });

        var pulled = await company.PullAsync();
        var pushed = await company.PushAsync();

        Assert.Equal(new AzureDevOpsPullSummary(1), pulled);
        Assert.Equal("Azure'da değişti", (await company.WorkItemAsync(itemId)).Title);
        var link = (await company.WorkItemLinkAsync(itemId))!;
        Assert.Equal(company.Azure.Items[externalId].Revision, link.ExternalRevision);
        Assert.Equal(AzureDevOpsSyncStatus.Synced, AzureDevOpsSyncRules.StatusOf(link, FakeAzureDevOpsClient.AgileProjectId));
        Assert.Equal(new AzureDevOpsPushSummary(0, 0), pushed);
        Assert.Empty(company.Azure.Updates);
    }

    [Fact]
    public async Task Pull_SameRevisionAgain_IsNotApplied()
    {
        var company = await LinkedCompanyAsync(database);
        var (_, externalId) = await company.CreateSentWorkItemAsync();
        company.Azure.ChangeInAzure(externalId, f => f with { Title = "Bir kez" });

        await company.PullAsync();
        var again = await company.PullAsync();

        Assert.Equal(new AzureDevOpsPullSummary(0), again);
    }

    [Theory]
    [InlineData("Active", WorkItemStatus.InProgress)]
    [InlineData("Resolved", WorkItemStatus.InReview)]
    [InlineData("Closed", WorkItemStatus.Done)]
    [InlineData("Removed", WorkItemStatus.Canceled)]
    public async Task Pull_StateChangedInAzure_MovesTheTask(string state, WorkItemStatus expected)
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync();
        company.Azure.ChangeInAzure(externalId, f => f with { State = state });

        await company.PullAsync();

        var item = await company.WorkItemAsync(itemId);
        Assert.Equal(expected, item.Status);
        Assert.Equal(expected == WorkItemStatus.Done, item.CompletedAt is not null);
        Assert.Equal(expected == WorkItemStatus.Canceled, item.CanceledAt is not null);
        Assert.Equal(state, (await company.WorkItemLinkAsync(itemId))!.ExternalState);
    }

    [Fact]
    public async Task Pull_StateInTheSameCategory_KeepsTheStatus()
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync(status: WorkItemStatus.Backlog);
        company.Azure.ChangeInAzure(externalId, f => f with { Title = "Yalnızca başlık", State = "New" });

        await company.PullAsync();

        var item = await company.WorkItemAsync(itemId);
        Assert.Equal(WorkItemStatus.Backlog, item.Status);
        Assert.Equal("Yalnızca başlık", item.Title);
    }

    [Fact]
    public async Task Pull_InReviewOnATypeWithoutResolved_StaysInReview()
    {
        // Basic has no Resolved: In Review was sent as Doing, and Doing coming back keeps it.
        var company = await LinkedCompanyAsync(database, agile: false);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync(status: WorkItemStatus.InReview);
        company.Azure.ChangeInAzure(externalId, f => f with { Title = "Başlık değişti" });

        await company.PullAsync();

        Assert.Equal("Doing", company.Azure.Items[externalId].Fields.State);
        Assert.Equal(WorkItemStatus.InReview, (await company.WorkItemAsync(itemId)).Status);
    }

    [Fact]
    public async Task Pull_ApprovalRequiredCompletedInAzure_StatusStaysWithAMessage()
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync(
            status: WorkItemStatus.InReview, requiresApproval: true);
        company.Azure.ChangeInAzure(externalId, f => f with { State = "Closed", Title = "Onaylı başlık" });

        var pulled = await company.PullAsync();

        var item = await company.WorkItemAsync(itemId);
        var link = (await company.WorkItemLinkAsync(itemId))!;
        Assert.Equal(new AzureDevOpsPullSummary(1), pulled);
        Assert.Equal(WorkItemStatus.InReview, item.Status);
        Assert.Equal("Onaylı başlık", item.Title);
        Assert.Equal(AzureDevOpsSyncRules.ApprovalRequired, link.LastError);
        Assert.Equal(AzureDevOpsSyncStatus.Synced, AzureDevOpsSyncRules.StatusOf(link, FakeAzureDevOpsClient.AgileProjectId));
        // Azure's state is not put back.
        Assert.Equal("Closed", company.Azure.Items[externalId].Fields.State);
    }

    [Fact]
    public async Task Pull_StartedInAzureWhileWaiting_StatusStaysWithTheAwaitedTasks()
    {
        var company = await LinkedCompanyAsync(database);
        var awaited = await company.CreateWorkItemAsync("Önce bu bitmeli");
        var (itemId, externalId) = await company.CreateSentWorkItemAsync("Bekleyen görev");
        await TestWorkItems.LinkAsync(database, itemId, awaited, company.TenantId);
        var awaitedCode = (await company.WorkItemAsync(awaited)).Code;
        company.Azure.ChangeInAzure(externalId, f => f with { State = "Active" });

        await company.PullAsync();

        var link = (await company.WorkItemLinkAsync(itemId))!;
        Assert.Equal(WorkItemStatus.Backlog, (await company.WorkItemAsync(itemId)).Status);
        Assert.StartsWith("Azure'daki durum Specta'ya yazılmadı.", link.LastError);
        Assert.Contains(awaitedCode, link.LastError);
    }

    [Fact]
    public async Task Pull_LaterAllowedChange_ClearsTheMessage()
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync(
            status: WorkItemStatus.InReview, requiresApproval: true);
        company.Azure.ChangeInAzure(externalId, f => f with { State = "Closed" });
        await company.PullAsync();

        company.Azure.ChangeInAzure(externalId, f => f with { State = "Active" });
        await company.PullAsync();

        Assert.Equal(WorkItemStatus.InProgress, (await company.WorkItemAsync(itemId)).Status);
        Assert.Null((await company.WorkItemLinkAsync(itemId))!.LastError);
    }

    [Theory]
    [InlineData(1, WorkItemPriority.Urgent)]
    [InlineData(4, WorkItemPriority.Low)]
    [InlineData(null, WorkItemPriority.None)]
    public async Task Pull_PriorityChangedInAzure_IsWritten(int? priority, WorkItemPriority expected)
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync();
        await company.ChangeWorkItemAsync(itemId, w => w.Priority = WorkItemPriority.Medium);
        await company.PushAsync();
        company.Azure.ChangeInAzure(externalId, f => f with { Priority = priority });

        await company.PullAsync();

        Assert.Equal(expected, (await company.WorkItemAsync(itemId)).Priority);
    }

    [Fact]
    public async Task Pull_TypeWithoutPriority_KeepsSpectasPriority()
    {
        var company = await LinkedCompanyAsync(database, agile: false);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync();
        await company.ChangeWorkItemAsync(itemId, w => w.Priority = WorkItemPriority.High);
        await company.PushAsync();
        company.Azure.ChangeInAzure(externalId, f => f with { Title = "Basic başlık" });

        await company.PullAsync();

        Assert.Equal(WorkItemPriority.High, (await company.WorkItemAsync(itemId)).Priority);
    }

    [Fact]
    public async Task Pull_AssignedInAzureToACompanyUser_AddsAndNotifiesThem()
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync();
        company.Azure.ChangeInAzure(externalId, f => f with { AssignedTo = company.Member.Email.ToUpperInvariant() });

        await company.PullAsync();
        var pushed = await company.PushAsync();

        Assert.Equal([company.Member.Id], (await company.WorkItemAsync(itemId)).Assignees.Select(a => a.UserId));
        var sent = Assert.Single(company.Notifications.Sent);
        Assert.Equal([company.Member.Id], sent.UserIds);
        Assert.EndsWith("görevine sorumlu olarak eklendiniz.", sent.Message);
        Assert.Equal(new AzureDevOpsPushSummary(0, 0), pushed);
    }

    [Fact]
    public async Task Pull_AssigneeUnknownOrCleared_ChangesNoAssignee()
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync();
        await company.ChangeWorkItemAsync(itemId, w => w.Assignees.Add(
            new WorkItemAssignee { ProjectId = company.ProjectId, UserId = company.Member.Id }));
        await company.PushAsync();

        company.Azure.ChangeInAzure(externalId, f => f with { AssignedTo = "yabanci@baska.com" });
        await company.PullAsync();
        company.Azure.ChangeInAzure(externalId, f => f with { AssignedTo = null });
        await company.PullAsync();

        Assert.Equal([company.Member.Id], (await company.WorkItemAsync(itemId)).Assignees.Select(a => a.UserId));
    }

    [Fact]
    public async Task Pull_FinishedInAzure_TellsTheWaitingTasksTheyCanStart()
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync("Önce biten");
        var waiting = await TestWorkItems.CreateAsync(
            database, company.ProjectId, "Bekleyen", assigneeIds: [company.Member.Id], tenantId: company.TenantId);
        await TestWorkItems.LinkAsync(database, waiting, itemId, company.TenantId);
        company.Azure.ChangeInAzure(externalId, f => f with { State = "Closed" });

        await company.PullAsync();

        var sent = Assert.Single(company.Notifications.Sent);
        Assert.Equal([company.Member.Id], sent.UserIds);
        Assert.EndsWith("Bekleyen görevi artık başlayabilir.", sent.Message);
    }

    [Fact]
    public async Task Pull_MovedToReviewOnATaskNeedingApproval_TellsTheApprovers()
    {
        var company = await LinkedCompanyAsync(database);
        var (_, externalId) = await company.CreateSentWorkItemAsync(
            status: WorkItemStatus.InProgress, requiresApproval: true);
        company.Azure.ChangeInAzure(externalId, f => f with { State = "Resolved" });

        await company.PullAsync();

        var sent = Assert.Single(company.Notifications.Sent);
        Assert.Equal(Permission.Approval, sent.Permission);
        Assert.EndsWith("görevi onayınızı bekliyor.", sent.Message);
    }

    [Fact]
    public async Task Pull_ProjectTakesNoRecords_WritesNothing()
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync("İlk başlık");
        await company.SetProjectStatusAsync(ProjectStatus.Postponed);
        company.Azure.ChangeInAzure(externalId, f => f with { Title = "Yazılmamalı" });

        var pulled = await company.PullAsync();

        Assert.Equal(new AzureDevOpsPullSummary(0), pulled);
        Assert.Equal(0, company.Azure.Queries);
        Assert.Equal("İlk başlık", (await company.WorkItemAsync(itemId)).Title);
    }

    [Fact]
    public async Task Pull_BothChangedSpectaLater_SpectaIsSentOverAzure()
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync();
        company.Azure.ChangeInAzure(externalId, f => f with { Title = "Azure" }, at: DateTime.UtcNow.AddSeconds(-5));
        await company.ChangeWorkItemAsync(itemId, w => w.Title = "Specta");

        var pulled = await company.PullAsync();
        await company.PushAsync();

        Assert.Equal(new AzureDevOpsPullSummary(0), pulled);
        Assert.Equal("Specta", (await company.WorkItemAsync(itemId)).Title);
        Assert.Equal("Specta", company.Azure.Items[externalId].Fields.Title);
    }

    [Fact]
    public async Task Pull_BothChangedAzureLater_AzureWinsAndNothingIsSent()
    {
        var company = await LinkedCompanyAsync(database);
        var (itemId, externalId) = await company.CreateSentWorkItemAsync();
        await company.ChangeWorkItemAsync(itemId, w => w.Title = "Specta");
        company.Azure.ChangeInAzure(externalId, f => f with { Title = "Azure" }, at: DateTime.UtcNow.AddSeconds(5));

        var pulled = await company.PullAsync();
        var pushed = await company.PushAsync();

        Assert.Equal(new AzureDevOpsPullSummary(1), pulled);
        Assert.Equal("Azure", (await company.WorkItemAsync(itemId)).Title);
        Assert.Equal(new AzureDevOpsPushSummary(0, 0), pushed);
        Assert.Equal("Azure", company.Azure.Items[externalId].Fields.Title);
    }

    [Fact]
    public async Task Pull_NextRun_AsksForChangesSinceTheLastRunMinusAMinute()
    {
        var company = await LinkedCompanyAsync(database);
        await company.CreateSentWorkItemAsync();

        await company.PullAsync();
        var lastPulledAt = (await company.ConnectionAsync()).LastPulledAt;
        await company.PullAsync();

        Assert.NotNull(lastPulledAt);
        Assert.Equal(lastPulledAt.Value.AddMinutes(-1), company.Azure.QueriedSince[^1], TimeSpan.FromMilliseconds(5));
    }

    [Fact]
    public async Task Pull_OneProjectOnly_DoesNotMoveTheStartingPoint()
    {
        var company = await LinkedCompanyAsync(database);
        await company.CreateSentWorkItemAsync();

        await company.PullAsync(company.ProjectId);

        Assert.Null((await company.ConnectionAsync()).LastPulledAt);
    }

    [Fact]
    public async Task Pull_AzureNotAnswering_KeepsTheStartingPoint()
    {
        var company = await LinkedCompanyAsync(database);
        var (_, externalId) = await company.CreateSentWorkItemAsync();
        await company.PullAsync();
        var before = (await company.ConnectionAsync()).LastPulledAt;
        company.Azure.ChangeInAzure(externalId, f => f with { Title = "Kaçmamalı" });
        company.Azure.FailWith = AzureDevOpsOutcome.Unavailable;

        var down = await company.PullAsync();
        company.Azure.FailWith = null;
        var up = await company.PullAsync();

        Assert.Equal(new AzureDevOpsPullSummary(0), down);
        Assert.Equal(new AzureDevOpsPullSummary(1), up);
        Assert.NotEqual(before, (await company.ConnectionAsync()).LastPulledAt);
    }

    [Fact]
    public async Task Pull_TokenRefused_StopsTheCompany()
    {
        var company = await LinkedCompanyAsync(database);
        await company.CreateSentWorkItemAsync();
        company.Azure.FailWith = AzureDevOpsOutcome.Unauthorized;

        var pulled = await company.PullAsync();

        Assert.Equal(new AzureDevOpsPullSummary(0, AzureDevOpsSyncRules.TokenExpired), pulled);
        Assert.Equal(AzureDevOpsSyncRules.TokenExpired, (await company.ConnectionAsync()).LastError);
    }

    [Fact]
    public async Task Pull_ItemNotOpenedBySpecta_IsIgnored()
    {
        var company = await LinkedCompanyAsync(database);
        await company.CreateSentWorkItemAsync();
        company.Azure.Items[5000] = new FakeAzureDevOpsClient.StoredItem(
            FakeAzureDevOpsClient.AgileProjectId, "User Story",
            new AzureDevOpsWorkItemFields("Azure'un kendi işi", "Active", 2, null), 3, DateTime.UtcNow);

        var pulled = await company.PullAsync();

        Assert.Equal(new AzureDevOpsPullSummary(0), pulled);
    }

    [Fact]
    public async Task Sync_ChangesOnBothSides_ArePulledAndSent()
    {
        var company = await LinkedCompanyAsync(database);
        var (_, externalId) = await company.CreateSentWorkItemAsync("Azure'da değişecek");
        var other = await company.CreateWorkItemAsync("Yeni görev");
        company.Azure.ChangeInAzure(externalId, f => f with { Title = "Azure'dan geldi" });

        var result = await company.ProjectsAsync(
            s => s.SyncAsync(company.ProjectId, CancellationToken.None), company.MemberUser);

        Assert.Equal(1, result.Pulled);
        Assert.Equal(1, result.Pushed);
        Assert.NotNull((await company.WorkItemLinkAsync(other))!.ExternalId);
    }
}
