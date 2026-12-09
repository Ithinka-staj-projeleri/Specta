using Isdlc.Application.Audit;
using Isdlc.Application.Audit.Dtos;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Meetings;
using Isdlc.Application.Meetings.Dtos;
using Isdlc.Application.Requirements;
using Isdlc.Application.Requirements.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Audit;
using Isdlc.Domain.Meetings;
using Isdlc.Domain.Requirements;
using Isdlc.Domain.Risks;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Audit;

/// <summary>
/// The Kayıt Geçmişi of a project on a real database. Changes are made through the real services, so these tests
/// also cover AuditLogInterceptor, which writes the log rows. Every test creates its own project (TestProjects).
/// In this fixture the signed-in user for saving is Elif Yılmaz. Expectations: docs/audit-api.md.
/// Cross test (PLANNING.md): Dide → Erva's modules.
/// </summary>
[Collection("Database")]
public class AuditServiceTests(DatabaseFixture database)
{
    private static readonly PageRequest FirstPage = new() { Page = 1, PageSize = 100 };

    private async Task<PagedResult<AuditLogDto>> ListAsync(
        int projectId, string? entityType = null, PageRequest? pageRequest = null)
    {
        await using var scope = database.CreateScope();
        var service = new AuditService(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>());
        return await service.ListProjectLogAsync(
            projectId, new AuditLogFilter { EntityType = entityType }, pageRequest ?? FirstPage, CancellationToken.None);
    }

    private async Task<PagedResult<AuditLogDto>> ListWorkItemAsync(int projectId, int workItemId)
    {
        await using var scope = database.CreateScope();
        var service = new AuditService(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>());
        return await service.ListProjectLogAsync(
            projectId, new AuditLogFilter { WorkItemId = workItemId }, FirstPage, CancellationToken.None);
    }

    /// <summary>Runs a change with a fresh scope, like one HTTP request.</summary>
    private async Task<T> InScopeAsync<T>(Func<IApplicationDbContext, int, Task<T>> action)
    {
        var analystId = await TestProjects.UserIdAsync(database, TestProjects.Analyst);
        await using var scope = database.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), analystId);
    }

    private Task<int> InScopeAsync(Func<IApplicationDbContext, Task> action) =>
        InScopeAsync(async (db, _) => { await action(db); return 0; });

    private static string? NewValueOf(AuditLogDto log, string field) =>
        Assert.Single(log.Changes, c => c.Field == field).NewValue;

    // ---- Basics ----

    [Fact]
    public async Task List_ProjectMissing_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => ListAsync(int.MaxValue));
    }

    [Fact]
    public async Task List_CreatedThenUpdated_NewestFirstWithFieldChanges()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var requirement = await InScopeAsync((db, userId) =>
            new RequirementService(db, new TestUser(userId)).CreateAsync(projectId, new CreateRequirementDto
            {
                Title = "Mobil onay", Priority = RequirementPriority.MustHave,
            }, CancellationToken.None));
        await InScopeAsync((db, userId) =>
            new RequirementService(db, new TestUser(userId)).UpdateStatusAsync(projectId, requirement.Id,
                new UpdateRequirementStatusDto { Status = RequirementStatus.Approved }, CancellationToken.None));

        var result = await ListAsync(projectId, "Requirement");

        Assert.Equal(2, result.TotalCount);
        var (updated, created) = (result.Items[0], result.Items[1]);

        Assert.Equal(AuditAction.Updated, updated.Action);
        Assert.Equal("GR-001", updated.RecordCode);
        Assert.Equal("Requirement", updated.EntityType);
        Assert.Equal(requirement.Id, updated.EntityId);
        Assert.Equal(new AuditFieldChangeDto("Status", "Draft", "Approved"), Assert.Single(updated.Changes));
        Assert.Equal("Elif Yılmaz", updated.PerformedBy.FullName);
        Assert.True(updated.PerformedAt >= created.PerformedAt);

        Assert.Equal(AuditAction.Created, created.Action);
        Assert.Equal(new AuditFieldChangeDto("Title", null, "Mobil onay"), Assert.Single(created.Changes, c => c.Field == "Title"));
        // Same on every row of a project's log, so it is never shown.
        Assert.DoesNotContain(result.Items.SelectMany(i => i.Changes), c => c.Field == "ProjectId");
    }

    // ---- References are shown readable ----

    [Fact]
    public async Task List_ProjectChange_ShowsPeopleInsteadOfIds_AndTheStatusName()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var managerId = await TestProjects.UserIdAsync(database, TestProjects.Manager);
        await InScopeAsync(async db =>
        {
            var project = await db.Projects.SingleAsync(p => p.Id == projectId);
            project.Status = ProjectStatus.Planned;
            db.ProjectAssignees.Add(new ProjectAssignee { ProjectId = projectId, UserId = managerId });
            await db.SaveChangesAsync();
        });

        var update = (await ListAsync(projectId, "Project")).Items[0];
        var assigned = (await ListAsync(projectId, "ProjectAssignee")).Items[0];

        Assert.Equal(AuditAction.Updated, update.Action);
        Assert.Equal((await TestProjects.GetAsync(database, projectId)).Code, update.RecordCode);
        Assert.Contains(new AuditFieldChangeDto("Status", "Active", "Planned"), update.Changes);
        Assert.Equal(AuditAction.Created, assigned.Action);
        Assert.Contains(new AuditFieldChangeDto("UserId", null, "Mert Kaya"), assigned.Changes);
    }

    [Fact]
    public async Task List_MeetingAction_ShowsOwnerNameAndMeetingCode()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var developerId = await TestProjects.UserIdAsync(database, TestProjects.Developer);
        await InScopeAsync((db, userId) =>
            new MeetingService(db, new TestUser(userId), new RecordingNotificationService(), TimeProvider.System)
                .CreateAsync(projectId, new CreateMeetingDto
                {
                    Type = MeetingType.General,
                    Date = new DateOnly(2026, 11, 5),
                    RecordedByUserId = userId,
                    Participants = [new MeetingParticipantDto { Name = "Elif Yılmaz" }, new MeetingParticipantDto { Name = "Can Öztürk" }],
                    Agenda = "Ekranlar",
                    Actions = [new MeetingActionDto { Title = "Ekran taslakları", OwnerUserId = developerId }],
                }, CancellationToken.None));

        var issue = Assert.Single((await ListAsync(projectId, "OpenIssue")).Items);

        Assert.Equal("AK-001", issue.RecordCode);
        Assert.Equal("Can Öztürk", NewValueOf(issue, "OwnerUserId"));
        // The meeting and its actions are saved together: the log must hold the meeting's real id, not a temporary one.
        Assert.Equal("TT-001", NewValueOf(issue, "SourceMeetingId"));

        var meeting = Assert.Single((await ListAsync(projectId, "Meeting")).Items);
        Assert.Equal("TT-001", meeting.RecordCode);
    }

    [Fact]
    public async Task List_Risk_HasItsCode()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var developerId = await TestProjects.UserIdAsync(database, TestProjects.Developer);
        await InScopeAsync(async db =>
        {
            db.Risks.Add(new Risk
            {
                ProjectId = projectId, Code = "RSK-001", Title = "ERP gecikmesi",
                Probability = 4, Impact = 5, OwnerUserId = developerId,
            });
            await db.SaveChangesAsync();
        });

        var risk = Assert.Single((await ListAsync(projectId, "Risk")).Items);

        Assert.Equal("RSK-001", risk.RecordCode);
        Assert.Equal("Can Öztürk", NewValueOf(risk, "OwnerUserId"));
    }

    // ---- Filter, paging and project boundary ----

    [Fact]
    public async Task List_FilterPagingAndOtherProjects()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var otherProjectId = await TestProjects.CreateAsync(database);
        foreach (var (id, title) in new[] { (projectId, "Birinci"), (projectId, "İkinci"), (otherProjectId, "Başka") })
        {
            await InScopeAsync((db, userId) => new RequirementService(db, new TestUser(userId)).CreateAsync(id,
                new CreateRequirementDto
                {
                    Title = title, Priority = RequirementPriority.CouldHave,
                }, CancellationToken.None));
        }

        var all = await ListAsync(projectId);
        var requirements = await ListAsync(projectId, "Requirement");
        var secondPage = await ListAsync(projectId, "Requirement", new PageRequest { Page = 2, PageSize = 1 });

        // The project's own "Created" row, its assignee's, and two requirements; the other project's requirement is not here.
        Assert.Equal(4, all.TotalCount);
        Assert.Equal(["GR-002", "GR-001"], requirements.Items.Select(x => x.RecordCode));
        Assert.Equal(2, secondPage.TotalCount);
        Assert.Equal("GR-001", Assert.Single(secondPage.Items).RecordCode);
        Assert.Single(all.Items, x => x.EntityType == "Project");
    }

    // ---- Old or damaged rows (written before a fix, or by hand) ----

    [Fact]
    public async Task List_OldOrDamagedRows_AreShownWithoutBreakingTheHistory()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var rowIds = await InScopeAsync(async (db, userId) =>
        {
            AuditLog Row(string changes, int entityId = int.MaxValue) => new()
            {
                EntityName = "OpenIssue",
                EntityId = entityId,
                ProjectId = projectId,
                Action = AuditAction.Updated,
                Changes = changes,
                UserId = userId,
                CreatedAt = DateTime.UtcNow,
            };

            var unknownUser = Row("""{"OwnerUserId":{"old":2147483000,"new":null}}""");
            var temporaryId = Row("""{"SourceMeetingId":{"old":null,"new":-2147482647}}""");
            var broken = Row("{bozuk");
            db.AuditLogs.AddRange(unknownUser, temporaryId, broken);
            await db.SaveChangesAsync();
            return (UnknownUser: unknownUser.Id, TemporaryId: temporaryId.Id, Broken: broken.Id);
        });

        var items = (await ListAsync(projectId, "OpenIssue")).Items.ToDictionary(x => x.Id);

        // A record that cannot be found keeps its id, so nothing in the history is hidden.
        Assert.Equal(new AuditFieldChangeDto("OwnerUserId", "2147483000", null), Assert.Single(items[rowIds.UnknownUser].Changes));
        // EF's temporary negative id never pointed to a real record: shown as unknown.
        Assert.Equal(new AuditFieldChangeDto("SourceMeetingId", null, null), Assert.Single(items[rowIds.TemporaryId].Changes));
        // Broken JSON: the row is still listed, just without field changes.
        Assert.Empty(items[rowIds.Broken].Changes);
        // The record itself cannot be found: no code.
        Assert.All(items.Values, x => Assert.Null(x.RecordCode));
    }

    // ---- Work items (Faz 8 · B4): the history in the work item's panel ----

    [Fact]
    public async Task List_WorkItemFilter_ShowsTheItemAndItsLinkRowsWithNames()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var developerId = await TestProjects.UserIdAsync(database, TestProjects.Developer);
        var labelId = await TestWorkItems.CreateLabelAsync(database);
        var awaited = await TestWorkItems.CreateAsync(database, projectId, "Kapsam onaylanır");
        var item = await TestWorkItems.CreateAsync(database, projectId, "Ekranlar çizilir");
        var other = await TestWorkItems.CreateAsync(database, projectId, "Başka görev");
        await TestWorkItems.LinkAsync(database, item, awaited);
        var labelName = await InScopeAsync(async (db, _) =>
        {
            db.WorkItemAssignees.Add(new WorkItemAssignee { ProjectId = projectId, WorkItemId = item, UserId = developerId });
            db.WorkItemLabels.Add(new WorkItemLabel { ProjectId = projectId, WorkItemId = item, LabelId = labelId });
            db.WorkItemAssignees.Add(new WorkItemAssignee { ProjectId = projectId, WorkItemId = other, UserId = developerId });
            await db.SaveChangesAsync();
            return await db.Labels.Where(l => l.Id == labelId).Select(l => l.Name).SingleAsync();
        });

        var logs = (await ListWorkItemAsync(projectId, item)).Items;

        Assert.Equal(
            ["WorkItem", "WorkItemAssignee", "WorkItemDependency", "WorkItemLabel"],
            logs.Select(l => l.EntityType).Order());
        Assert.All(logs, l => Assert.Equal("GRV-002", l.RecordCode));
        Assert.Equal("Can Öztürk", NewValueOf(Assert.Single(logs, l => l.EntityType == "WorkItemAssignee"), "UserId"));
        Assert.Equal(labelName, NewValueOf(Assert.Single(logs, l => l.EntityType == "WorkItemLabel"), "LabelId"));
        Assert.Equal("GRV-001", NewValueOf(Assert.Single(logs, l => l.EntityType == "WorkItemDependency"), "WaitsForId"));

        // The awaited item's history shows who waits for it.
        var awaitedLogs = (await ListWorkItemAsync(projectId, awaited)).Items;
        Assert.Single(awaitedLogs, l => l.EntityType == "WorkItemDependency");
    }

    [Fact]
    public async Task List_WorkItemRequirement_ShowsTheRequirementCode()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var item = await TestWorkItems.CreateAsync(database, projectId, "Panel ekranı");
        var requirementCode = await InScopeAsync(async (db, _) =>
        {
            var requirement = new Requirement
            {
                ProjectId = projectId, Code = "GR-001", Title = "Bayi puanını görebilmeli", Priority = RequirementPriority.MustHave,
            };
            db.Requirements.Add(requirement);
            await db.SaveChangesAsync();
            var workItem = await db.WorkItems.SingleAsync(w => w.Id == item);
            workItem.RequirementId = requirement.Id;
            await db.SaveChangesAsync();
            return requirement.Code;
        });

        var logs = (await ListWorkItemAsync(projectId, item)).Items;

        Assert.Equal(requirementCode, NewValueOf(Assert.Single(logs, l => l.Changes.Any(c => c.Field == "RequirementId")), "RequirementId"));
    }

    [Fact]
    public async Task List_RemovedAssignee_IsLoggedByWhoRemovedIt()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var developerId = await TestProjects.UserIdAsync(database, TestProjects.Developer);
        var item = await TestWorkItems.CreateAsync(database, projectId);
        // Added by Can; the scope below (Elif) removes it.
        await InScopeAsync(async db =>
        {
            db.WorkItemAssignees.Add(new WorkItemAssignee
            {
                ProjectId = projectId, WorkItemId = item, UserId = developerId, CreatedById = developerId,
            });
            await db.SaveChangesAsync();
        });
        var analystId = await InScopeAsync(async (db, userId) =>
        {
            db.WorkItemAssignees.Remove(await db.WorkItemAssignees.SingleAsync(a => a.WorkItemId == item));
            await db.SaveChangesAsync();
            return userId;
        });

        var removed = Assert.Single((await ListWorkItemAsync(projectId, item)).Items, l => l.Action == AuditAction.Deleted);

        Assert.Equal(analystId, removed.PerformedBy.Id);
        Assert.Equal("Can Öztürk", Assert.Single(removed.Changes, c => c.Field == "UserId").OldValue);
    }

    [Fact]
    public async Task List_WorkItemOfAnotherProject_ThrowsNotFound()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var otherProjectId = await TestProjects.CreateAsync(database);
        var item = await TestWorkItems.CreateAsync(database, otherProjectId);

        await Assert.ThrowsAsync<NotFoundException>(() => ListWorkItemAsync(projectId, item));
    }
}
