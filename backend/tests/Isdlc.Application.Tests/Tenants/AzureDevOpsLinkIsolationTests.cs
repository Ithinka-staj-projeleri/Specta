using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Integrations;
using Isdlc.Application.Integrations.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Integrations;

namespace Isdlc.Application.Tests.Tenants;

/// <summary>
/// Faz 9 separation for project links and sending: one company never sees, links or sends another company's projects and
/// work items, and sending for one company writes nothing of the other. Rules: docs/azure-devops.md → 9.
/// </summary>
[Collection("Database")]
public class AzureDevOpsLinkIsolationTests(DatabaseFixture database)
{
    [Fact]
    public async Task OtherCompanysProject_IsNotFound()
    {
        var a = await AzureDevOpsTestCompany.OpenAsync(database);
        var b = await AzureDevOpsTestCompany.OpenAsync(database);
        await a.LinkAsync();
        var itemOfA = await a.CreateWorkItemAsync();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            b.ProjectsAsync(s => s.GetLinkAsync(a.ProjectId, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            b.ProjectsAsync(s => s.ListWorkItemLinksAsync(a.ProjectId, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => b.ProjectsAsync(s => s.SaveLinkAsync(
            a.ProjectId,
            new SaveAzureDevOpsProjectLinkDto { AzureProjectId = FakeAzureDevOpsClient.AgileProjectId, WorkItemType = "User Story" },
            CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            b.ProjectsAsync(s => s.SendWorkItemAsync(a.ProjectId, itemOfA, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            b.ProjectsAsync(s => s.SyncAsync(a.ProjectId, CancellationToken.None)));
    }

    [Fact]
    public async Task OtherCompanysWorkItem_InOwnLinkedProject_IsNotFound()
    {
        var a = await AzureDevOpsTestCompany.OpenAsync(database);
        var b = await AzureDevOpsTestCompany.OpenAsync(database);
        await b.LinkAsync();
        var itemOfA = await a.CreateWorkItemAsync();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            b.ProjectsAsync(s => s.SendWorkItemAsync(b.ProjectId, itemOfA, CancellationToken.None)));
    }

    [Fact]
    public async Task Push_OneCompany_SendsOnlyItsOwnItemsWithItsOwnConnection()
    {
        var a = await AzureDevOpsTestCompany.OpenAsync(database);
        var b = await AzureDevOpsTestCompany.OpenAsync(database);
        await a.LinkAsync();
        await b.LinkAsync();
        var itemOfA = await a.CreateWorkItemAsync("A'nın görevi");
        var itemOfB = await b.CreateWorkItemAsync("B'nin görevi");

        var summary = await a.PushAsync();

        Assert.Equal(new AzureDevOpsPushSummary(1, 0), summary);
        Assert.Equal("A'nın görevi", Assert.Single(a.Azure.Items).Value.Fields.Title);
        Assert.Empty(b.Azure.Items);
        Assert.NotNull((await a.WorkItemLinkAsync(itemOfA))!.ExternalId);
        Assert.Null((await b.WorkItemLinkAsync(itemOfB))!.ExternalId);
    }

    [Fact]
    public async Task SameAzureItemNumber_InTwoCompanies_IsAllowed()
    {
        // Two companies may connect the same organization; the number is unique only within a company.
        var a = await AzureDevOpsTestCompany.OpenAsync(database);
        var b = await AzureDevOpsTestCompany.OpenAsync(database);
        await a.LinkAsync();
        await b.LinkAsync();
        var itemOfA = await a.CreateWorkItemAsync();
        var itemOfB = await b.CreateWorkItemAsync();

        await a.PushAsync();
        await b.PushAsync();

        // Each fake starts numbering at 1000.
        Assert.Equal((await a.WorkItemLinkAsync(itemOfA))!.ExternalId, (await b.WorkItemLinkAsync(itemOfB))!.ExternalId);
    }

    [Fact]
    public async Task Pull_SameAzureNumberInTwoCompanies_ChangesOnlyTheOwnTask()
    {
        var a = await AzureDevOpsTestCompany.OpenAsync(database);
        var b = await AzureDevOpsTestCompany.OpenAsync(database);
        await a.LinkAsync();
        await b.LinkAsync();
        var (itemOfA, externalOfA) = await a.CreateSentWorkItemAsync("A'nın görevi");
        var (itemOfB, externalOfB) = await b.CreateSentWorkItemAsync("B'nin görevi");
        Assert.Equal(externalOfA, externalOfB);
        a.Azure.ChangeInAzure(externalOfA, f => f with { Title = "A Azure'da değişti", State = "Closed" });

        await a.PullAsync();

        Assert.Equal("A Azure'da değişti", (await a.WorkItemAsync(itemOfA)).Title);
        var ofB = await b.WorkItemAsync(itemOfB);
        Assert.Equal("B'nin görevi", ofB.Title);
        Assert.Equal(Domain.WorkItems.WorkItemStatus.Backlog, ofB.Status);
    }

    [Fact]
    public async Task Pull_AssignedToAnotherCompanysUser_IsNotAdded()
    {
        var a = await AzureDevOpsTestCompany.OpenAsync(database);
        var b = await AzureDevOpsTestCompany.OpenAsync(database);
        await a.LinkAsync();
        var (itemOfA, externalOfA) = await a.CreateSentWorkItemAsync();
        a.Azure.ChangeInAzure(externalOfA, f => f with { AssignedTo = b.Member.Email });

        await a.PullAsync();

        Assert.Empty((await a.WorkItemAsync(itemOfA)).Assignees);
        Assert.Empty(a.Notifications.Sent);
    }
}
