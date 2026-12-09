using Isdlc.Application.Integrations;

namespace Isdlc.Application.Tests.Integrations;

/// <summary>
/// Azure DevOps in memory: one organization with two projects, work items kept in a dictionary, and switches to make a call
/// fail. Remembers every call. Tests never call Azure.
/// </summary>
public sealed class FakeAzureDevOpsClient(AzureDevOpsCheckResult result = AzureDevOpsCheckResult.Ok) : IAzureDevOpsClient
{
    public static readonly Guid BasicProjectId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid AgileProjectId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    /// <summary>Basic process: no Resolved, no Removed, no priority.</summary>
    public static readonly AzureDevOpsWorkItemType BasicTask = new(
        "Task",
        [new("To Do", "Proposed"), new("Doing", "InProgress"), new("Done", "Completed")],
        HasPriority: false);

    /// <summary>Agile process: every category, with priority.</summary>
    public static readonly AzureDevOpsWorkItemType AgileStory = new(
        "User Story",
        [
            new("New", "Proposed"), new("Active", "InProgress"), new("Resolved", "Resolved"),
            new("Closed", "Completed"), new("Removed", "Removed"),
        ],
        HasPriority: true);

    public record StoredItem(Guid ProjectId, string Type, AzureDevOpsWorkItemFields Fields, int Revision, DateTime ChangedAt);

    public AzureDevOpsCheckResult Result { get; set; } = result;

    public List<(string OrganizationUrl, string Token)> Checks { get; } = [];

    public Dictionary<int, StoredItem> Items { get; } = [];

    public List<(int Id, AzureDevOpsWorkItemFields Fields)> Updates { get; } = [];

    /// <summary>Every list and write call answers this instead, while it is set.</summary>
    public AzureDevOpsOutcome? FailWith { get; set; }

    /// <summary>Only work item writes answer this, while it is set; the lists still work.</summary>
    public AzureDevOpsOutcome? FailWritesWith { get; set; }

    /// <summary>Addresses Azure does not know: a write assigning to one of them is Rejected.</summary>
    public HashSet<string> UnknownPeople { get; } = [];

    public int Calls { get; private set; }

    private int _nextId = 1000;

    public Task<AzureDevOpsCheckResult> CheckConnectionAsync(
        string organizationUrl, string token, CancellationToken cancellationToken)
    {
        Checks.Add((organizationUrl, token));
        return Task.FromResult(Result);
    }

    public Task<AzureDevOpsResult<IReadOnlyList<AzureDevOpsProject>>> ListProjectsAsync(
        string organizationUrl, string token, CancellationToken cancellationToken) =>
        Answer<IReadOnlyList<AzureDevOpsProject>>(
            [new AzureDevOpsProject(AgileProjectId, "Agile Proje"), new AzureDevOpsProject(BasicProjectId, "Basic Proje")]);

    public Task<AzureDevOpsResult<IReadOnlyList<AzureDevOpsWorkItemType>>> ListWorkItemTypesAsync(
        string organizationUrl, string token, Guid projectId, CancellationToken cancellationToken)
    {
        if (projectId == BasicProjectId)
        {
            return Answer<IReadOnlyList<AzureDevOpsWorkItemType>>([BasicTask]);
        }

        return projectId == AgileProjectId
            ? Answer<IReadOnlyList<AzureDevOpsWorkItemType>>([AgileStory])
            : Task.FromResult(new AzureDevOpsResult<IReadOnlyList<AzureDevOpsWorkItemType>>(AzureDevOpsOutcome.NotFound));
    }

    public Task<AzureDevOpsResult<AzureDevOpsWorkItem>> CreateWorkItemAsync(
        string organizationUrl, string token, Guid projectId, string workItemType, AzureDevOpsWorkItemFields fields,
        CancellationToken cancellationToken)
    {
        if (Refuse<AzureDevOpsWorkItem>(fields) is { } refused)
        {
            return refused;
        }

        var id = _nextId++;
        Items[id] = new StoredItem(projectId, workItemType, fields, 1, DateTime.UtcNow);
        return Answer(new AzureDevOpsWorkItem(id, 1, fields.State, $"https://dev.azure.com/ornek/_workitems/edit/{id}"));
    }

    public Task<AzureDevOpsResult<AzureDevOpsWorkItem>> UpdateWorkItemAsync(
        string organizationUrl, string token, int workItemId, AzureDevOpsWorkItemFields fields,
        CancellationToken cancellationToken)
    {
        if (Refuse<AzureDevOpsWorkItem>(fields) is { } refused)
        {
            return refused;
        }

        if (!Items.TryGetValue(workItemId, out var item))
        {
            return Task.FromResult(new AzureDevOpsResult<AzureDevOpsWorkItem>(AzureDevOpsOutcome.NotFound));
        }

        Updates.Add((workItemId, fields));
        var stored = item with { Fields = fields, Revision = item.Revision + 1, ChangedAt = DateTime.UtcNow };
        Items[workItemId] = stored;
        return Answer(new AzureDevOpsWorkItem(workItemId, stored.Revision, fields.State, null));
    }

    /// <summary>How many times the changed items were asked for.</summary>
    public int Queries { get; private set; }

    /// <summary>The moments the changed items were asked for since.</summary>
    public List<DateTime> QueriedSince { get; } = [];

    /// <summary>A person changes the item in Azure: a new revision, changed now unless <paramref name="at"/> is given.</summary>
    public void ChangeInAzure(int id, Func<AzureDevOpsWorkItemFields, AzureDevOpsWorkItemFields> change, DateTime? at = null)
    {
        var item = Items[id];
        Items[id] = item with
        {
            Fields = change(item.Fields), Revision = item.Revision + 1, ChangedAt = at ?? DateTime.UtcNow,
        };
    }

    public Task<AzureDevOpsResult<IReadOnlyList<int>>> QueryChangedWorkItemsAsync(
        string organizationUrl, string token, Guid projectId, DateTime changedSince, CancellationToken cancellationToken)
    {
        Queries++;
        QueriedSince.Add(changedSince);
        return Answer<IReadOnlyList<int>>(Items
            .Where(i => i.Value.ProjectId == projectId && i.Value.ChangedAt >= changedSince)
            .Select(i => i.Key)
            .Order()
            .ToList());
    }

    public Task<AzureDevOpsResult<IReadOnlyList<AzureDevOpsWorkItemSnapshot>>> GetWorkItemsAsync(
        string organizationUrl, string token, IReadOnlyCollection<int> workItemIds, CancellationToken cancellationToken)
    {
        Assert.InRange(workItemIds.Count, 1, 200);
        return Answer<IReadOnlyList<AzureDevOpsWorkItemSnapshot>>(workItemIds
            .Where(Items.ContainsKey)
            .Select(id =>
            {
                var item = Items[id];
                return new AzureDevOpsWorkItemSnapshot(
                    id, item.Revision, item.Type, item.Fields.Title, item.Fields.State, item.Fields.Priority,
                    string.IsNullOrEmpty(item.Fields.AssignedTo) ? null : item.Fields.AssignedTo, item.ChangedAt);
            })
            .ToList());
    }

    private Task<AzureDevOpsResult<T>> Answer<T>(T value)
    {
        Calls++;
        return Task.FromResult(FailWith is { } outcome
            ? new AzureDevOpsResult<T>(outcome, Message: "sahte hata")
            : AzureDevOpsResult<T>.Success(value));
    }

    private Task<AzureDevOpsResult<T>>? Refuse<T>(AzureDevOpsWorkItemFields fields)
    {
        if ((FailWith ?? FailWritesWith) is { } outcome)
        {
            Calls++;
            return Task.FromResult(new AzureDevOpsResult<T>(outcome, Message: "sahte hata"));
        }

        if (fields.AssignedTo is { } person && UnknownPeople.Contains(person))
        {
            Calls++;
            return Task.FromResult(new AzureDevOpsResult<T>(AzureDevOpsOutcome.Rejected, Message: "Kişi bulunamadı."));
        }

        return null;
    }
}
