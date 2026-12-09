using System.Text.Json.Nodes;
using Isdlc.Application.Integrations;
using Isdlc.Domain.Integrations;
using Isdlc.Domain.WorkItems;
using Isdlc.Infrastructure.Integrations;

namespace Isdlc.Application.Tests.Integrations;

/// <summary>
/// The pure rules of sending to Azure DevOps: Specta's status to an Azure state in processes with and without Resolved /
/// Removed, priority, description, a link's status, and the JSON Patch document. Expectations: docs/azure-devops.md → 4, 5.
/// </summary>
public class AzureDevOpsSyncRulesTests
{
    [Theory]
    [InlineData(WorkItemStatus.Backlog, "New", "To Do")]
    [InlineData(WorkItemStatus.Todo, "New", "To Do")]
    [InlineData(WorkItemStatus.InProgress, "Active", "Doing")]
    [InlineData(WorkItemStatus.InReview, "Resolved", "Doing")]
    [InlineData(WorkItemStatus.Done, "Closed", "Done")]
    [InlineData(WorkItemStatus.Canceled, "Removed", "Done")]
    [InlineData(WorkItemStatus.Duplicate, "Removed", "Done")]
    public void ToState_EveryStatus_GoesToTheStateOfItsCategory(WorkItemStatus status, string agile, string basic)
    {
        Assert.Equal(agile, AzureDevOpsSyncRules.ToState(status, FakeAzureDevOpsClient.AgileStory.States));
        Assert.Equal(basic, AzureDevOpsSyncRules.ToState(status, FakeAzureDevOpsClient.BasicTask.States));
    }

    [Fact]
    public void ToState_SeveralStatesInACategory_TakesTheFirst()
    {
        AzureDevOpsState[] states = [new("Yeni", "Proposed"), new("Onaylandı", "Proposed"), new("Bitti", "Completed")];

        Assert.Equal("Yeni", AzureDevOpsSyncRules.ToState(WorkItemStatus.Todo, states));
    }

    [Fact]
    public void ToState_CategoryMissing_ReturnsNull()
    {
        AzureDevOpsState[] states = [new("Yeni", "Proposed"), new("Bitti", "Completed")];

        Assert.Null(AzureDevOpsSyncRules.ToState(WorkItemStatus.InProgress, states));
    }

    [Theory]
    [InlineData(WorkItemPriority.Urgent, 1)]
    [InlineData(WorkItemPriority.High, 2)]
    [InlineData(WorkItemPriority.Medium, 3)]
    [InlineData(WorkItemPriority.Low, 4)]
    [InlineData(WorkItemPriority.None, null)]
    public void ToPriority_EveryPriority(WorkItemPriority priority, int? expected)
    {
        Assert.Equal(expected, AzureDevOpsSyncRules.ToPriority(priority));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("Düz metin", "Düz metin")]
    [InlineData("a\r\nb\nc", "a<br>b<br>c")]
    [InlineData("<script>x</script> & \"q\"", "&lt;script&gt;x&lt;/script&gt; &amp; &quot;q&quot;")]
    public void ToHtml_EscapesAndKeepsLineBreaks(string? text, string? expected)
    {
        Assert.Equal(expected, AzureDevOpsSyncRules.ToHtml(text));
    }

    [Theory]
    [InlineData(true, false, 1, 0, AzureDevOpsSyncStatus.Pending)]
    [InlineData(true, false, 3, 3, AzureDevOpsSyncStatus.Synced)]
    [InlineData(true, true, 3, 1, AzureDevOpsSyncStatus.Failed)]
    [InlineData(false, false, 3, 1, AzureDevOpsSyncStatus.Paused)]
    [InlineData(false, true, 3, 1, AzureDevOpsSyncStatus.Paused)]
    public void StatusOf_EveryCombination(
        bool linkedToSameProject, bool isFailed, int changeCount, int pushedChangeCount, AzureDevOpsSyncStatus expected)
    {
        var azureProjectId = Guid.NewGuid();
        Guid? linkedTo = linkedToSameProject ? azureProjectId : Guid.NewGuid();

        Assert.Equal(
            expected, AzureDevOpsSyncRules.StatusOf(azureProjectId, isFailed, changeCount, pushedChangeCount, linkedTo));
    }

    [Fact]
    public void StatusOf_ProjectNotLinked_IsPaused()
    {
        Assert.Equal(AzureDevOpsSyncStatus.Paused, AzureDevOpsSyncRules.StatusOf(Guid.NewGuid(), false, 1, 0, null));
    }

    [Fact]
    public void Rejected_LongMessage_FitsTheColumn()
    {
        var message = AzureDevOpsSyncRules.Rejected(new string('x', 5000));

        Assert.Equal(AzureDevOpsWorkItemLink.LastErrorMaxLength, message.Length);
        Assert.StartsWith("Azure DevOps işi kabul etmedi: ", message);
    }

    private static readonly AzureDevOpsWorkItemFields Fields = new(
        "Başlık", "New", 2, "kisi@ornek.com", "Açıklama", "Ekip\\Analiz", "Specta");

    private static Dictionary<string, JsonNode?> Operations(JsonArray document) =>
        document.ToDictionary(op => (string)op!["path"]!, op => op!["value"]);

    [Fact]
    public void PatchDocument_NewItem_SendsEveryField()
    {
        var operations = Operations(HttpAzureDevOpsClient.PatchDocument(Fields, isNew: true));

        Assert.Equal(
            ["/fields/System.Title", "/fields/System.State", "/fields/Microsoft.VSTS.Common.Priority",
                "/fields/System.AssignedTo", "/fields/System.Description", "/fields/System.AreaPath", "/fields/System.Tags"],
            operations.Keys);
        Assert.Equal(2, operations["/fields/Microsoft.VSTS.Common.Priority"]!.GetValue<int>());
    }

    [Fact]
    public void PatchDocument_Update_SendsOnlySynchronizedFieldsAndClearsAMissingAssignee()
    {
        var operations = Operations(HttpAzureDevOpsClient.PatchDocument(
            Fields with { Priority = null, AssignedTo = null }, isNew: false));

        Assert.Equal(["/fields/System.Title", "/fields/System.State", "/fields/System.AssignedTo"], operations.Keys);
        Assert.Equal(string.Empty, (string?)operations["/fields/System.AssignedTo"]);
    }

    [Fact]
    public void PatchDocument_NewItemWithoutOptionalFields_LeavesThemOut()
    {
        var operations = Operations(HttpAzureDevOpsClient.PatchDocument(
            new AzureDevOpsWorkItemFields("Başlık", "New", null, null), isNew: true));

        Assert.Equal(["/fields/System.Title", "/fields/System.State"], operations.Keys);
    }
}
