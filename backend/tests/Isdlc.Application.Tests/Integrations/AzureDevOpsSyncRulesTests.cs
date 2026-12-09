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

    // ---- Azure → Specta ----

    private static readonly string[] AgileCategories = ["Proposed", "InProgress", "Resolved", "Completed", "Removed"];
    private static readonly string[] BasicCategories = ["Proposed", "InProgress", "Completed"];

    [Theory]
    // Proposed: Backlog and Todo stay, anything else goes back to Todo.
    [InlineData(WorkItemStatus.Backlog, "Proposed", WorkItemStatus.Backlog)]
    [InlineData(WorkItemStatus.Todo, "Proposed", WorkItemStatus.Todo)]
    [InlineData(WorkItemStatus.InProgress, "Proposed", WorkItemStatus.Todo)]
    [InlineData(WorkItemStatus.Done, "Proposed", WorkItemStatus.Todo)]
    [InlineData(WorkItemStatus.Backlog, "InProgress", WorkItemStatus.InProgress)]
    [InlineData(WorkItemStatus.InReview, "InProgress", WorkItemStatus.InProgress)]
    [InlineData(WorkItemStatus.InProgress, "Resolved", WorkItemStatus.InReview)]
    [InlineData(WorkItemStatus.InReview, "Resolved", WorkItemStatus.InReview)]
    [InlineData(WorkItemStatus.InProgress, "Completed", WorkItemStatus.Done)]
    [InlineData(WorkItemStatus.Canceled, "Completed", WorkItemStatus.Done)]
    [InlineData(WorkItemStatus.Done, "Removed", WorkItemStatus.Canceled)]
    [InlineData(WorkItemStatus.Duplicate, "Removed", WorkItemStatus.Duplicate)]
    [InlineData(WorkItemStatus.Canceled, "Removed", WorkItemStatus.Canceled)]
    public void FromCategory_AgileType(WorkItemStatus current, string category, WorkItemStatus expected)
    {
        Assert.Equal(expected, AzureDevOpsSyncRules.FromCategory(current, category, AgileCategories));
    }

    [Theory]
    // In Review was sent as In Progress and Canceled / Duplicate as Completed: coming back they stay.
    [InlineData(WorkItemStatus.InReview, "InProgress", WorkItemStatus.InReview)]
    [InlineData(WorkItemStatus.InProgress, "InProgress", WorkItemStatus.InProgress)]
    [InlineData(WorkItemStatus.Canceled, "Completed", WorkItemStatus.Canceled)]
    [InlineData(WorkItemStatus.Duplicate, "Completed", WorkItemStatus.Duplicate)]
    [InlineData(WorkItemStatus.Done, "Completed", WorkItemStatus.Done)]
    [InlineData(WorkItemStatus.Todo, "Completed", WorkItemStatus.Done)]
    public void FromCategory_BasicType(WorkItemStatus current, string category, WorkItemStatus expected)
    {
        Assert.Equal(expected, AzureDevOpsSyncRules.FromCategory(current, category, BasicCategories));
    }

    [Fact]
    public void FromCategory_EveryStatusSentAndReadBack_StaysTheSame()
    {
        foreach (var type in new[] { FakeAzureDevOpsClient.AgileStory, FakeAzureDevOpsClient.BasicTask })
        {
            var categories = type.States.Select(s => s.Category).ToHashSet();
            foreach (var status in Enum.GetValues<WorkItemStatus>())
            {
                var state = AzureDevOpsSyncRules.ToState(status, type.States)!;
                var category = AzureDevOpsSyncRules.CategoryOf(state, type.States)!;

                Assert.Equal(status, AzureDevOpsSyncRules.FromCategory(status, category, categories));
            }
        }
    }

    [Fact]
    public void FromCategory_UnknownCategory_ReturnsNull()
    {
        Assert.Null(AzureDevOpsSyncRules.FromCategory(WorkItemStatus.Todo, "Kendi kategorimiz", AgileCategories));
    }

    [Fact]
    public void CategoryOf_IgnoresCaseAndUnknownStates()
    {
        Assert.Equal("Resolved", AzureDevOpsSyncRules.CategoryOf("resolved", FakeAzureDevOpsClient.AgileStory.States));
        Assert.Null(AzureDevOpsSyncRules.CategoryOf("Yok", FakeAzureDevOpsClient.AgileStory.States));
    }

    [Theory]
    [InlineData(1, WorkItemPriority.Urgent)]
    [InlineData(2, WorkItemPriority.High)]
    [InlineData(3, WorkItemPriority.Medium)]
    [InlineData(4, WorkItemPriority.Low)]
    [InlineData(null, WorkItemPriority.None)]
    [InlineData(7, WorkItemPriority.None)]
    public void FromPriority_EveryValue(int? priority, WorkItemPriority expected)
    {
        Assert.Equal(expected, AzureDevOpsSyncRules.FromPriority(priority));
    }

    [Fact]
    public void AzureWins_OnlyWhenStrictlyLater()
    {
        var at = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);

        Assert.True(AzureDevOpsSyncRules.AzureWins(at, at.AddSeconds(1)));
        Assert.False(AzureDevOpsSyncRules.AzureWins(at, at));
        Assert.False(AzureDevOpsSyncRules.AzureWins(at, at.AddSeconds(-1)));
    }

    [Fact]
    public void StatusNotApplied_SaysWhy()
    {
        Assert.Equal(
            "Azure'daki durum Specta'ya yazılmadı. Bu görev başlamadan önce şu görevler bitmeli: GRV-003 Kapsam",
            AzureDevOpsSyncRules.StatusNotApplied("Bu görev başlamadan önce şu görevler bitmeli: GRV-003 Kapsam"));
    }

    [Fact]
    public void ReadSnapshot_ReadsAzuresFields()
    {
        var item = JsonNode.Parse("""
            {
              "id": 42, "rev": 7,
              "fields": {
                "System.WorkItemType": "User Story", "System.Title": "Başlık", "System.State": "Active",
                "Microsoft.VSTS.Common.Priority": 2,
                "System.AssignedTo": { "displayName": "Ayşe", "uniqueName": "ayse@ornek.com" },
                "System.ChangedDate": "2026-12-09T08:15:30.123Z"
              }
            }
            """)!;

        var snapshot = HttpAzureDevOpsClient.ReadSnapshot(item);

        Assert.Equal(
            new AzureDevOpsWorkItemSnapshot(
                42, 7, "User Story", "Başlık", "Active", 2, "ayse@ornek.com",
                new DateTime(2026, 12, 9, 8, 15, 30, 123, DateTimeKind.Utc)),
            snapshot);
        Assert.Equal(DateTimeKind.Utc, snapshot.ChangedDate.Kind);
    }

    [Fact]
    public void ReadSnapshot_EmptyFieldsAreLeftOutByAzure()
    {
        var snapshot = HttpAzureDevOpsClient.ReadSnapshot(JsonNode.Parse("""
            { "id": 1, "rev": 1, "fields": { "System.Title": "T", "System.State": "New",
              "System.ChangedDate": "2026-12-09T08:00:00Z" } }
            """)!);

        Assert.Null(snapshot.Priority);
        Assert.Null(snapshot.AssignedTo);
    }

    [Fact]
    public void ChangedSinceQuery_UsesTheProjectAndTheMomentInUtc()
    {
        var query = HttpAzureDevOpsClient.ChangedSinceQuery(new DateTime(2026, 12, 9, 8, 5, 9, 500, DateTimeKind.Utc));

        Assert.Equal(
            "SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = @project " +
            "AND [System.ChangedDate] >= '2026-12-09T08:05:09Z' ORDER BY [System.Id]",
            query);
    }
}
