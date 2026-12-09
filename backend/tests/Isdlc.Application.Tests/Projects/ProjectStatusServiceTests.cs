using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Projects;
using Isdlc.Application.Projects.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Projects;

/// <summary>
/// A project's status on a real database (Faz 8, kararlar 17–17b): the status endpoint, the rejection / postponement decision and
/// taking a project back. Every test creates its own project. The rules themselves: ProjectStatusRulesTests.
/// Seed users: Elif (Analysis), Mert (Approval), Ayşe (Project management), Can (none of these).
/// Expectations: docs/work-items.md → 3.4, 4.7.
/// </summary>
[Collection("Database")]
public class ProjectStatusServiceTests(DatabaseFixture database)
{
    private async Task<(T Result, RecordingNotificationService Notifications)> AsAsync<T>(
        string email, Func<IProjectStatusService, Task<T>> action)
    {
        var userId = await TestProjects.UserIdAsync(database, email);
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var user = new TestUser(userId);
        var notifications = new RecordingNotificationService();
        var service = new ProjectStatusService(db, user, notifications, new ProjectService(db, user, new RecordingNotificationService()));
        return (await action(service), notifications);
    }

    private async Task<ProjectDto> ChangeAsync(string email, int projectId, ProjectStatus status) =>
        (await AsAsync(email, s => s.ChangeStatusAsync(projectId, new ChangeProjectStatusDto { Status = status }, default))).Result;

    private static RejectProjectDto Reject() => new() { Decision = TestDecisions.Form() };

    private static PostponeProjectDto Postpone() => new()
    {
        Decision = TestDecisions.Form("Bütçe yeni yılda belli olacak."),
        ReevaluationDate = TestDecisions.DecisionDate.AddMonths(2),
    };

    // ---- The status endpoint ----

    [Theory]
    [InlineData(ProjectStatus.UnderReview, ProjectStatus.Planned)]
    [InlineData(ProjectStatus.Planned, ProjectStatus.Active)]
    [InlineData(ProjectStatus.Active, ProjectStatus.Lost)]
    public async Task ChangeStatus_FreeMove_AnyoneMayMakeIt(ProjectStatus from, ProjectStatus to)
    {
        var projectId = await TestProjects.CreateAsync(database, from);

        var project = await ChangeAsync(TestProjects.Developer, projectId, to);

        Assert.Equal((to, ProjectStatusRules.CategoryOf(to)), (project.Status, project.StatusCategory));
    }

    [Fact]
    public async Task ChangeStatus_Closing_NeedsProjectManagement()
    {
        var projectId = await TestProjects.CreateAsync(database);

        await Assert.ThrowsAsync<ForbiddenException>(() => ChangeAsync(TestProjects.Analyst, projectId, ProjectStatus.Closed));
        var closed = await ChangeAsync(TestProjects.ProjectManager, projectId, ProjectStatus.Closed);
        await Assert.ThrowsAsync<ForbiddenException>(() => ChangeAsync(TestProjects.Analyst, projectId, ProjectStatus.Active));

        Assert.Equal(ProjectStatus.Closed, closed.Status);
    }

    [Theory]
    [InlineData(ProjectStatus.Rejected)]
    [InlineData(ProjectStatus.Postponed)]
    public async Task ChangeStatus_ToADecisionStatus_GoesThroughTheForm(ProjectStatus to)
    {
        var projectId = await TestProjects.CreateAsync(database);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => ChangeAsync(TestProjects.Manager, projectId, to));

        Assert.Equal(ProjectStatusRules.UseDecisionFormMessage, error.Message);
        Assert.Equal(ProjectStatus.Active, (await TestProjects.GetAsync(database, projectId)).Status);
    }

    [Fact]
    public async Task ChangeStatus_UnknownProject_Is404()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => ChangeAsync(TestProjects.Analyst, int.MaxValue, ProjectStatus.Planned));
    }

    // ---- Reject and postpone (rejection / postponement decision) ----

    [Fact]
    public async Task Reject_WithApproval_SavesTheFormAndTellsTheTeam()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.UnderReview);

        var (project, notifications) = await AsAsync(TestProjects.Manager, s => s.RejectAsync(projectId, Reject(), default));

        Assert.Equal(ProjectStatus.Rejected, project.Status);
        var decision = Assert.Single((await AsAsync(TestProjects.Analyst, s => s.GetRequestDecisionsAsync(projectId, default))).Result);
        // RecordedBy is the audit user: in tests the fixture's (not the TestUser), in the API the signed-in user.
        Assert.Equal((RequestDecisionKind.Reject, TestDecisions.DecisionDate), (decision.Decision, decision.DecisionDate));
        // The project's owner (Elif) is told.
        var sent = Assert.Single(notifications.Sent);
        Assert.Equal([await TestProjects.UserIdAsync(database, TestProjects.Analyst)], sent.UserIds);
    }

    [Fact]
    public async Task Reject_WithoutApproval_Is403AndChangesNothing()
    {
        var projectId = await TestProjects.CreateAsync(database);

        await Assert.ThrowsAsync<ForbiddenException>(() => AsAsync(TestProjects.ProjectManager, s => s.RejectAsync(projectId, Reject(), default)));

        Assert.Equal(ProjectStatus.Active, (await TestProjects.GetAsync(database, projectId)).Status);
        Assert.Empty((await AsAsync(TestProjects.Analyst, s => s.GetRequestDecisionsAsync(projectId, default))).Result);
    }

    [Theory]
    [InlineData(ProjectStatus.Closed)]
    [InlineData(ProjectStatus.Postponed)]
    public async Task Reject_ProjectThatTakesNoRecords_Is409(ProjectStatus status)
    {
        var projectId = await TestProjects.CreateAsync(database, status);

        await Assert.ThrowsAsync<ConflictException>(() => AsAsync(TestProjects.Manager, s => s.RejectAsync(projectId, Reject(), default)));
    }

    [Fact]
    public async Task Postpone_KeepsTheReevaluationDate()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.UnderReview);

        var (project, notifications) = await AsAsync(TestProjects.Manager, s => s.PostponeAsync(projectId, Postpone(), default));

        Assert.Equal(ProjectStatus.Postponed, project.Status);
        var decision = Assert.Single((await AsAsync(TestProjects.Analyst, s => s.GetRequestDecisionsAsync(projectId, default))).Result);
        Assert.Equal((RequestDecisionKind.Postpone, TestDecisions.DecisionDate.AddMonths(2)), (decision.Decision, decision.ReevaluationDate));
        Assert.Contains($"yeniden değerlendirme tarihi {TestDecisions.DecisionDate.AddMonths(2):dd.MM.yyyy}", Assert.Single(notifications.Sent).Message);
    }

    // ---- Take back ----

    [Fact]
    public async Task Resume_Postponed_BackToUnderReviewByDefault_ThenTakesRecordsAgain()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.Postponed);

        var (project, _) = await AsAsync(TestProjects.Manager, s => s.ResumeAsync(projectId, new ResumeProjectDto(), default));

        Assert.Equal(ProjectStatus.UnderReview, project.Status);
        Assert.True(ProjectStatusRules.TakesRecords(project.Status));
    }

    [Fact]
    public async Task Resume_Rejected_ToAnOpenStatusOfChoice()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.Rejected);

        var (project, _) = await AsAsync(TestProjects.Manager,
            s => s.ResumeAsync(projectId, new ResumeProjectDto { Status = ProjectStatus.Active }, default));

        Assert.Equal(ProjectStatus.Active, project.Status);
    }

    [Fact]
    public async Task Resume_ProjectNotOnHold_Is400()
    {
        var projectId = await TestProjects.CreateAsync(database);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            AsAsync(TestProjects.Manager, s => s.ResumeAsync(projectId, new ResumeProjectDto(), default)));

        Assert.Equal(ProjectStatusRules.NotOnHoldMessage, error.Message);
    }

    [Fact]
    public async Task Resume_WithoutApproval_Is403()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.Postponed);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            AsAsync(TestProjects.ProjectManager, s => s.ResumeAsync(projectId, new ResumeProjectDto(), default)));
    }

    // ---- The decisions list ----

    [Fact]
    public async Task RequestDecisions_NewestFirst()
    {
        var projectId = await TestProjects.CreateAsync(database);
        await AsAsync(TestProjects.Manager, s => s.PostponeAsync(projectId, Postpone(), default));
        await AsAsync(TestProjects.Manager, s => s.ResumeAsync(projectId, new ResumeProjectDto(), default));
        await AsAsync(TestProjects.Manager, s => s.RejectAsync(projectId, Reject(), default));

        var decisions = (await AsAsync(TestProjects.Analyst, s => s.GetRequestDecisionsAsync(projectId, default))).Result;

        Assert.Equal([RequestDecisionKind.Reject, RequestDecisionKind.Postpone], decisions.Select(d => d.Decision));
    }
}
