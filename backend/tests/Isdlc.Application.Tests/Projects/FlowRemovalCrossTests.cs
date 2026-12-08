using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Projects;
using Isdlc.Application.Projects.Dtos;
using Isdlc.Application.Search;
using Isdlc.Application.Search.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Projects;

/// <summary>
/// The project without its flow (Faz 8 · B8) against its contract (docs/work-items.md → 3.4, 3.5, 4.7, 9) on a real
/// database: the edges the module's own tests leave out. A status of another company's project, which statuses take
/// records as the project moves back and forth, taking back to a status that takes no records, the decision forms on a
/// finished project, work items of a process improvement, and work items in the general search. Every test creates its
/// own project and searches for its own word. Cross test (PLANNING.md): Baran → Dide's modules.
/// Seed users: Elif (Analysis), Mert (Approval), Ayşe (Project management), Can (none of these).
/// </summary>
[Collection("Database")]
public class FlowRemovalCrossTests(DatabaseFixture database)
{
    private static string NewWord() => $"zq{Guid.NewGuid():N}"[..10];

    private async Task<T> AsAsync<T>(string email, Func<IProjectStatusService, Task<T>> action, int? tenantId = null)
    {
        var userId = await TestProjects.UserIdAsync(database, email, tenantId);
        await using var scope = tenantId is { } id ? database.CreateScope(id) : database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var user = tenantId is { } tenant ? new TestUser(userId, tenant) : new TestUser(userId);
        var service = new ProjectStatusService(
            db, user, new RecordingNotificationService(), new ProjectService(db, user, new RecordingNotificationService()));
        return await action(service);
    }

    private Task<ProjectDto> ChangeAsync(string email, int projectId, ProjectStatus status) =>
        AsAsync(email, s => s.ChangeStatusAsync(projectId, new ChangeProjectStatusDto { Status = status }, default));

    /// <summary>The shared rule every project record goes through before it is written (ProjectAccess).</summary>
    private async Task<bool> TakesRecordsAsync(int projectId)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        try
        {
            await db.GetWritableProjectAsync(projectId, default);
            return true;
        }
        catch (ConflictException error)
        {
            Assert.Equal(ProjectAccess.NotWritableMessage, error.Message);
            return false;
        }
    }

    private async Task<SearchResultDto> SearchAsync(string text, int? tenantId = null)
    {
        await using var scope = tenantId is { } id ? database.CreateScope(id) : database.CreateScope();
        return await new SearchService(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>())
            .SearchAsync(text, default);
    }

    // ---- Project status (3.4, 3.5, 4.7) ----

    [Fact]
    public async Task ChangeStatus_AnotherCompanysProject_IsNotFoundAndUnchanged()
    {
        var projectId = await TestProjects.CreateAsync(database, tenantId: database.DenemeId);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            AsAsync(TestProjects.ProjectManager, s =>
                s.ChangeStatusAsync(projectId, new ChangeProjectStatusDto { Status = ProjectStatus.Closed }, default)));

        await using var scope = database.CreateScope(database.DenemeId);
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Assert.Equal(ProjectStatus.Active, (await db.Projects.AsNoTracking().SingleAsync(p => p.Id == projectId)).Status);
    }

    [Fact]
    public async Task ChangeStatus_LostAndBack_AnyoneMay_AndRecordsFollowTheStatus()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.UnderReview);
        Assert.True(await TakesRecordsAsync(projectId));

        await ChangeAsync(TestProjects.Developer, projectId, ProjectStatus.Lost);
        Assert.False(await TakesRecordsAsync(projectId));

        await ChangeAsync(TestProjects.Developer, projectId, ProjectStatus.Redirected);
        Assert.False(await TakesRecordsAsync(projectId));

        var back = await ChangeAsync(TestProjects.Developer, projectId, ProjectStatus.Planned);
        Assert.Equal(ProjectStatus.Planned, back.Status);
        Assert.True(await TakesRecordsAsync(projectId));
    }

    [Fact]
    public async Task ChangeStatus_ReopeningAClosedProject_NeedsProjectManagement_ThenTakesRecordsAgain()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.Closed);
        Assert.False(await TakesRecordsAsync(projectId));

        await Assert.ThrowsAsync<ForbiddenException>(() => ChangeAsync(TestProjects.Analyst, projectId, ProjectStatus.Active));
        await ChangeAsync(TestProjects.ProjectManager, projectId, ProjectStatus.Active);

        Assert.True(await TakesRecordsAsync(projectId));
    }

    [Theory]
    [InlineData(ProjectStatus.Postponed)]
    [InlineData(ProjectStatus.Rejected)]
    public async Task ChangeStatus_OutOfADecision_GoesThroughTakingBack(ProjectStatus decided)
    {
        var projectId = await TestProjects.CreateAsync(database, decided);

        // The status endpoint is not a way around the Approval permission that taking back needs.
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            ChangeAsync(TestProjects.Developer, projectId, ProjectStatus.Active));

        Assert.Equal(decided, (await TestProjects.GetAsync(database, projectId)).Status);
    }

    [Theory]
    [InlineData(ProjectStatus.Closed)]
    [InlineData(ProjectStatus.Lost)]
    [InlineData(ProjectStatus.Postponed)]
    public async Task Resume_ToAStatusThatTakesNoRecords_Is400AndStaysOnHold(ProjectStatus to)
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.Rejected);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            AsAsync(TestProjects.Manager, s => s.ResumeAsync(projectId, new ResumeProjectDto { Status = to }, default)));

        Assert.Equal(ProjectStatus.Rejected, (await TestProjects.GetAsync(database, projectId)).Status);
    }

    [Theory]
    [InlineData(ProjectStatus.Closed)]
    [InlineData(ProjectStatus.Lost)]
    [InlineData(ProjectStatus.Postponed)]
    public async Task Postpone_ProjectThatTakesNoRecords_Is409AndWritesNoDecision(ProjectStatus status)
    {
        var projectId = await TestProjects.CreateAsync(database, status);
        var form = new PostponeProjectDto
        {
            Decision = TestDecisions.Form("Bütçe yeni yılda belli olacak."),
            ReevaluationDate = TestDecisions.DecisionDate.AddMonths(2),
        };

        await Assert.ThrowsAsync<ConflictException>(() =>
            AsAsync(TestProjects.Manager, s => s.PostponeAsync(projectId, form, default)));

        var decisions = await AsAsync(TestProjects.Manager, s => s.GetRequestDecisionsAsync(projectId, default));
        Assert.Empty(decisions);
        Assert.Equal(status, (await TestProjects.GetAsync(database, projectId)).Status);
    }

    [Fact]
    public async Task Resume_AnotherCompanysProject_IsNotFound()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.Postponed, tenantId: database.DenemeId);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            AsAsync(TestProjects.Manager, s => s.ResumeAsync(projectId, new ResumeProjectDto(), default)));
    }

    [Fact]
    public async Task Search_WorkItemTitle_FindsItWithItsProject()
    {
        var word = NewWord();
        var projectId = await TestProjects.CreateAsync(database);
        var project = await TestProjects.GetAsync(database, projectId);
        var workItemId = await TestWorkItems.CreateAsync(database, projectId, $"Kapsam {word} onaylanır");

        var result = await SearchAsync(word.ToUpperInvariant());

        var found = Assert.Single(result.WorkItems.Items);
        Assert.Equal(1, result.WorkItems.TotalCount);
        Assert.Equal(
            (workItemId, $"Kapsam {word} onaylanır", nameof(WorkItemStatus.Backlog), projectId, project.Code, project.Name),
            (found.Id, found.Title, found.Status, found.ProjectId, found.ProjectCode, found.ProjectName));
        Assert.StartsWith("GRV-", found.Code, StringComparison.Ordinal);
        // A work item is not a project record of the other kinds.
        Assert.Empty(result.OpenIssues.Items);
        Assert.Empty(result.Risks.Items);
    }

    [Fact]
    public async Task Search_WorkItems_FinishedOnesComeAfterTheOpenOnes_FiveAndTheTotal()
    {
        var word = NewWord();
        var projectId = await TestProjects.CreateAsync(database);
        var done = await TestWorkItems.CreateAsync(database, projectId, $"{word} 1", WorkItemStatus.Done);
        var canceled = await TestWorkItems.CreateAsync(database, projectId, $"{word} 2", WorkItemStatus.Canceled);
        var duplicate = await TestWorkItems.CreateAsync(database, projectId, $"{word} 3", WorkItemStatus.Duplicate);
        var open = new List<int>();
        foreach (var status in new[] { WorkItemStatus.Backlog, WorkItemStatus.InProgress, WorkItemStatus.InReview })
        {
            open.Add(await TestWorkItems.CreateAsync(database, projectId, $"{word} {status}", status));
        }

        var result = await SearchAsync(word);

        Assert.Equal(6, result.WorkItems.TotalCount);
        Assert.Equal(5, result.WorkItems.Items.Count);
        Assert.Equal(open.OrderDescending(), result.WorkItems.Items.Take(3).Select(x => x.Id));
        Assert.Equal([duplicate, canceled], result.WorkItems.Items.Skip(3).Select(x => x.Id));
        Assert.DoesNotContain(done, result.WorkItems.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task Search_WorkItemOfAProjectThatTakesNoRecords_IsStillFound()
    {
        var word = NewWord();
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.Closed);
        await TestWorkItems.CreateAsync(database, projectId, $"Arşiv {word}");

        Assert.Single((await SearchAsync(word)).WorkItems.Items);
    }

    [Fact]
    public async Task Search_AnotherCompanysWorkItem_IsNotFound()
    {
        var word = NewWord();
        var projectId = await TestProjects.CreateAsync(database, tenantId: database.DenemeId);
        await TestWorkItems.CreateAsync(database, projectId, $"Gizli {word}", tenantId: database.DenemeId);

        var ithinka = await SearchAsync(word);
        var deneme = await SearchAsync(word, database.DenemeId);

        Assert.Equal(0, ithinka.WorkItems.TotalCount);
        Assert.Equal(1, deneme.WorkItems.TotalCount);
    }
}
