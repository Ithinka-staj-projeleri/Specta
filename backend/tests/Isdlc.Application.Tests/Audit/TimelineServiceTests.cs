using Isdlc.Application.Audit;
using Isdlc.Application.Audit.Dtos;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Meetings;
using Isdlc.Application.Meetings.Dtos;
using Isdlc.Application.OpenIssues;
using Isdlc.Application.OpenIssues.Dtos;
using Isdlc.Application.Requirements;
using Isdlc.Application.Requirements.Dtos;
using Isdlc.Application.Risks;
using Isdlc.Application.Risks.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Meetings;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Requirements;
using Isdlc.Domain.Risks;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Audit;

/// <summary>
/// A project's timeline on a real database. Records are made through the real services (so the audit log rows the
/// timeline reads are real); a status change is saved through EF, so it is in the audit log too.
/// Expectations: docs/audit-api.md → Zaman çizelgesi; Faz 8 (statuses and completed work items in place of steps):
/// docs/work-items.md → 8.
/// The tests under "Cross tests" are the cross test (PLANNING.md): Dide → Erva's modules.
/// </summary>
[Collection("Database")]
public class TimelineServiceTests(DatabaseFixture database)
{
    private static readonly PageRequest FirstPage = new() { Page = 1, PageSize = 100 };

    private async Task<PagedResult<TimelineEventDto>> ListAsync(int projectId, PageRequest? pageRequest = null)
    {
        await using var scope = database.CreateScope();
        var service = new TimelineService(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>());
        return await service.ListProjectTimelineAsync(projectId, pageRequest ?? FirstPage, CancellationToken.None);
    }

    private async Task<T> InScopeAsync<T>(Func<IApplicationDbContext, int, Task<T>> action)
    {
        var analystId = await TestProjects.UserIdAsync(database, TestProjects.Analyst);
        await using var scope = database.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), analystId);
    }

    private Task<int> SetProjectStatusAsync(int projectId, ProjectStatus status) =>
        InScopeAsync(async (db, _) =>
        {
            (await db.Projects.SingleAsync(p => p.Id == projectId)).Status = status;
            return await db.SaveChangesAsync(CancellationToken.None);
        });

    private Task<int> SetWorkItemStatusAsync(int workItemId, WorkItemStatus status) =>
        InScopeAsync(async (db, _) =>
        {
            (await db.WorkItems.SingleAsync(w => w.Id == workItemId)).Status = status;
            return await db.SaveChangesAsync(CancellationToken.None);
        });

    [Fact]
    public async Task List_ProjectMissing_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => ListAsync(int.MaxValue));
    }

    [Fact]
    public async Task List_NewProject_HasOnlyTheCreatedEvent()
    {
        var projectId = await TestProjects.CreateAsync(database);

        var result = await ListAsync(projectId);

        var created = Assert.Single(result.Items);
        Assert.Equal(TimelineEventKind.Created, created.Kind);
        Assert.Equal("Test projesi (Active)", created.Title);
        Assert.Equal(1, result.TotalCount);
    }

    [Fact]
    public async Task List_StatusChanges_NewestFirstWithTheNewStatus()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.UnderReview);
        await SetProjectStatusAsync(projectId, ProjectStatus.Planned);
        await SetProjectStatusAsync(projectId, ProjectStatus.Active);

        var changes = (await ListAsync(projectId)).Items.Where(e => e.Kind == TimelineEventKind.Status).ToList();

        Assert.Equal([ProjectStatus.Active, ProjectStatus.Planned], changes.Select(s => s.Status));
        var project = await TestProjects.GetAsync(database, projectId);
        Assert.All(changes, c => Assert.Equal((project.Code, project.Name), (c.RecordCode, c.Title)));
        Assert.Equal("Elif Yılmaz", changes[0].PerformedBy.FullName);
    }

    [Fact]
    public async Task List_WorkItemCompleted_IsAnEventButOtherStatusChangesAreNot()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var itemId = await TestWorkItems.CreateAsync(database, projectId, "Kapsam onaylanır");
        await SetWorkItemStatusAsync(itemId, WorkItemStatus.InProgress);
        await SetWorkItemStatusAsync(itemId, WorkItemStatus.Done);

        var completed = Assert.Single((await ListAsync(projectId)).Items, e => e.Kind == TimelineEventKind.WorkItemCompleted);

        Assert.Equal(itemId, completed.RecordId);
        Assert.Equal("GRV-001", completed.RecordCode);
        Assert.Equal("Kapsam onaylanır", completed.Title);
    }

    [Fact]
    public async Task List_MeetingWithADecision_ShowsTheMeetingOnItsDateAndTheDecision()
    {
        var projectId = await TestProjects.CreateAsync(database);
        await InScopeAsync((db, userId) =>
            new MeetingService(db, new TestUser(userId), new RecordingNotificationService(), TimeProvider.System)
                .CreateAsync(projectId, new CreateMeetingDto
                {
                    Type = MeetingType.General,
                    Date = new DateOnly(2026, 11, 5),
                    RecordedByUserId = userId,
                    Participants = [new MeetingParticipantDto { Name = "Elif Yılmaz" }],
                    Agenda = "- Ekranlar\n- Raporlar",
                    Summary = "Ekranlar konuşuldu.",
                    Decisions = ["Raporlar PDF olarak da alınacak"],
                }, CancellationToken.None));

        var items = (await ListAsync(projectId)).Items;

        var meeting = Assert.Single(items, e => e.Kind == TimelineEventKind.Meeting);
        Assert.True(meeting.DateOnly);
        Assert.Equal(new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc), meeting.OccurredAt);
        Assert.Equal("TT-001", meeting.RecordCode);
        Assert.Equal("Ekranlar", meeting.Title);
        Assert.Equal(MeetingType.General, meeting.MeetingType);
        Assert.Equal("Ekranlar konuşuldu.", meeting.Note);

        var decision = Assert.Single(items, e => e.Kind == TimelineEventKind.Decision);
        Assert.Equal("Raporlar PDF olarak da alınacak", decision.Title);
        Assert.StartsWith("AK-", decision.RecordCode);
    }

    [Fact]
    public async Task List_RequirementApproved_IsAnEventButOtherStatusChangesAreNot()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await InScopeAsync((db, userId) =>
            new RequirementService(db, new TestUser(userId)).CreateAsync(projectId, new CreateRequirementDto
            {
                Type = RequirementType.Functional, Title = "Mobil onay", Priority = RequirementPriority.MustHave,
            }, CancellationToken.None));

        async Task SetStatusAsync(RequirementStatus status) => await InScopeAsync((db, userId) =>
            new RequirementService(db, new TestUser(userId)).UpdateStatusAsync(projectId, requirement.Id,
                new UpdateRequirementStatusDto { Status = status }, CancellationToken.None));

        await SetStatusAsync(RequirementStatus.InReview);
        await SetStatusAsync(RequirementStatus.Approved);

        var items = (await ListAsync(projectId)).Items;

        var approved = Assert.Single(items, e => e.Kind == TimelineEventKind.RequirementApproved);
        Assert.Equal(requirement.Id, approved.RecordId);
        Assert.Equal(requirement.Code, approved.RecordCode);
        Assert.Equal("Mobil onay", approved.Title);
    }

    [Fact]
    public async Task List_Paging_CountsEveryEventAndReturnsThePage()
    {
        var projectId = await TestProjects.CreateAsync(database);
        await SetProjectStatusAsync(projectId, ProjectStatus.Planned);
        await SetProjectStatusAsync(projectId, ProjectStatus.Active);
        await SetProjectStatusAsync(projectId, ProjectStatus.Planned);

        var page = await ListAsync(projectId, new PageRequest { Page = 2, PageSize = 2 });

        Assert.Equal(4, page.TotalCount); // three status changes and the project's creation
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(TimelineEventKind.Created, page.Items[^1].Kind);
    }

    // ---- Cross tests (PLANNING.md): Dide → Erva's modules ----

    private static UpdateRiskDto RiskForm(int ownerId, RiskStatus status, string title = "Veri taşıma gecikir") => new()
    {
        Title = title,
        Category = RiskCategory.Technical,
        Probability = 3,
        Impact = 4,
        OwnerUserId = ownerId,
        Status = status,
    };

    private Task<T> WithRisksAsync<T>(Func<IRiskService, int, Task<T>> action) =>
        InScopeAsync((db, userId) =>
            action(new RiskService(db, new TestUser(userId), new RecordingNotificationService()), userId));

    private Task<RiskDto> CreateRiskAsync(int projectId) =>
        WithRisksAsync((service, userId) =>
            service.CreateAsync(projectId, RiskForm(userId, RiskStatus.Open), CancellationToken.None));

    private Task<RiskDto> UpdateRiskAsync(int projectId, int riskId, RiskStatus status, string title = "Veri taşıma gecikir") =>
        WithRisksAsync((service, userId) =>
            service.UpdateAsync(projectId, riskId, RiskForm(userId, status, title), CancellationToken.None));

    private Task<RequirementDto> SetRequirementStatusAsync(int projectId, int requirementId, RequirementStatus status) =>
        InScopeAsync((db, userId) =>
            new RequirementService(db, new TestUser(userId)).UpdateStatusAsync(projectId, requirementId,
                new UpdateRequirementStatusDto { Status = status }, CancellationToken.None));

    private Task<OpenIssueDto> CreateOpenIssueAsync(int projectId, OpenIssueType type, string title) =>
        InScopeAsync((db, userId) =>
            new OpenIssueService(db, new TestUser(userId), new RecordingNotificationService(), TimeProvider.System)
                .CreateAsync(projectId, new CreateOpenIssueDto { Type = type, Title = title, OwnerUserId = userId },
                    CancellationToken.None));

    [Fact]
    public async Task List_RiskClosed_IsAnEventButMonitoringIsNot()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var risk = await CreateRiskAsync(projectId);

        await UpdateRiskAsync(projectId, risk.Id, RiskStatus.Monitoring);
        Assert.DoesNotContain((await ListAsync(projectId)).Items, e => e.Kind == TimelineEventKind.RiskClosed);

        await UpdateRiskAsync(projectId, risk.Id, RiskStatus.Closed);

        var closed = Assert.Single((await ListAsync(projectId)).Items, e => e.Kind == TimelineEventKind.RiskClosed);
        Assert.Equal(risk.Id, closed.RecordId);
        Assert.Equal(risk.Code, closed.RecordCode);
        Assert.Equal("Veri taşıma gecikir", closed.Title);
        Assert.Equal("Elif Yılmaz", closed.PerformedBy.FullName);
        Assert.False(closed.DateOnly);
    }

    [Fact]
    public async Task List_RiskClosedTwice_ShowsBothClosingsWithTheCurrentTitle()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var risk = await CreateRiskAsync(projectId);

        await UpdateRiskAsync(projectId, risk.Id, RiskStatus.Closed);
        // An edit that does not change the status is not a new closing.
        await UpdateRiskAsync(projectId, risk.Id, RiskStatus.Closed, "Veri taşıma iki hafta gecikir");
        await UpdateRiskAsync(projectId, risk.Id, RiskStatus.Open, "Veri taşıma iki hafta gecikir");
        await UpdateRiskAsync(projectId, risk.Id, RiskStatus.Closed, "Veri taşıma iki hafta gecikir");

        var closings = (await ListAsync(projectId)).Items.Where(e => e.Kind == TimelineEventKind.RiskClosed).ToList();

        Assert.Equal(2, closings.Count);
        Assert.All(closings, c => Assert.Equal("Veri taşıma iki hafta gecikir", c.Title));
        Assert.True(closings[0].OccurredAt >= closings[1].OccurredAt);
    }

    [Fact]
    public async Task List_RequirementApprovedAgainAfterReview_ShowsTwoApprovals()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await InScopeAsync((db, userId) =>
            new RequirementService(db, new TestUser(userId)).CreateAsync(projectId, new CreateRequirementDto
            {
                Type = RequirementType.Functional, Title = "Raporu PDF al", Priority = RequirementPriority.ShouldHave,
            }, CancellationToken.None));

        await SetRequirementStatusAsync(projectId, requirement.Id, RequirementStatus.Approved);
        await SetRequirementStatusAsync(projectId, requirement.Id, RequirementStatus.InReview);
        await SetRequirementStatusAsync(projectId, requirement.Id, RequirementStatus.Approved);
        await SetRequirementStatusAsync(projectId, requirement.Id, RequirementStatus.Cancelled);

        var approvals = (await ListAsync(projectId)).Items.Where(e => e.Kind == TimelineEventKind.RequirementApproved).ToList();

        Assert.Equal(2, approvals.Count);
        Assert.All(approvals, a => Assert.Equal(requirement.Code, a.RecordCode));
    }

    [Fact]
    public async Task List_OnlyDecisionOpenIssuesAreEvents()
    {
        var projectId = await TestProjects.CreateAsync(database);
        await CreateOpenIssueAsync(projectId, OpenIssueType.Question, "Raporlar hangi formatta?");
        await CreateOpenIssueAsync(projectId, OpenIssueType.Action, "Örnek rapor gönderilecek");
        var decision = await CreateOpenIssueAsync(projectId, OpenIssueType.Decision, "Raporlar Excel olarak alınacak");

        var items = (await ListAsync(projectId)).Items;

        var only = Assert.Single(items, e => e.Kind == TimelineEventKind.Decision);
        Assert.Equal(decision.Id, only.RecordId);
        Assert.Equal(decision.Code, only.RecordCode);
        Assert.Equal("Raporlar Excel olarak alınacak", only.Title);
        Assert.Equal(2, items.Count); // the decision and the project's creation
    }

    [Fact]
    public async Task List_AnotherProjectsRecords_AreNotShown()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var otherId = await TestProjects.CreateAsync(database);
        var otherRisk = await CreateRiskAsync(otherId);
        await UpdateRiskAsync(otherId, otherRisk.Id, RiskStatus.Closed);
        await CreateOpenIssueAsync(otherId, OpenIssueType.Decision, "Başka projenin kararı");
        await SetProjectStatusAsync(otherId, ProjectStatus.Planned);

        var created = Assert.Single((await ListAsync(projectId)).Items);

        Assert.Equal(TimelineEventKind.Created, created.Kind);
    }
}
