using Isdlc.Application.Automations;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Tests.Agents;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Domain.Automations;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Meetings;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Isdlc.Application.Tests.Automations;

/// <summary>
/// A company of its own for one automation test, so the runs of other tests never mix: the first user (who records
/// everything the scope saves) opens the requests and writes the minutes, the second is assigned, the third is the
/// administrator who switches the automations.
/// </summary>
public sealed class AutomationTestCompany
{
    private readonly DatabaseFixture _database;

    private AutomationTestCompany(DatabaseFixture database, int tenantId, int requesterId, int assigneeId, int adminId)
    {
        _database = database;
        TenantId = tenantId;
        RequesterId = requesterId;
        AssigneeId = assigneeId;
        AdminId = adminId;
    }

    public int TenantId { get; }
    public int RequesterId { get; }
    public int AssigneeId { get; }
    public int AdminId { get; }

    public static async Task<AutomationTestCompany> CreateAsync(
        DatabaseFixture database, bool aiOn = true, params AutomationKind[] enabled)
    {
        int tenantId;
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            var tenant = new Tenant
            {
                Code = $"oto-{Guid.NewGuid():N}"[..20], Name = "Otomasyon A.Ş.", CreatedAt = DateTime.UtcNow,
                AiEnabled = aiOn, AiDataSharingAllowed = aiOn,
            };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var requester = await TestUsers.CreateAsync(database, null, permission: Permission.Analysis, tenantId: tenantId);
        var assignee = await TestUsers.CreateAsync(database, null, tenantId: tenantId);
        var admin = await TestUsers.CreateAsync(database, null, tenantId: tenantId, isTenantAdmin: true);
        var company = new AutomationTestCompany(database, tenantId, requester.Id, assignee.Id, admin.Id);

        await using (var scope = database.CreateScope(tenantId))
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            db.AutomationSettings.AddRange(enabled.Select(kind => new AutomationSetting
            {
                Kind = kind, IsEnabled = true, UpdatedAt = DateTime.UtcNow, UpdatedById = admin.Id,
            }));
            await db.SaveChangesAsync();
        }

        return company;
    }

    /// <summary>A request (project) of the company, assigned to the second user.</summary>
    public async Task<(int Id, string Code)> RequestAsync(
        ProjectStatus status = ProjectStatus.UnderReview, string? name = null, RequestType type = RequestType.Unsure,
        DateTime? createdAt = null)
    {
        var id = await TestProjects.CreateAsync(_database, status, tenantId: TenantId);
        await using var scope = _database.CreateScope(TenantId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
        var project = await db.Projects.Include(p => p.Assignees).SingleAsync(p => p.Id == id);
        project.Name = name ?? project.Name;
        project.Type = type;
        project.Assignees.Add(new ProjectAssignee { UserId = AssigneeId });
        await db.SaveChangesAsync();
        if (createdAt is { } at)
        {
            await db.Projects.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAt, at));
        }

        return (id, project.Code);
    }

    /// <summary>Minutes of the project, written by the first user; with summary null and next steps null it has no text.</summary>
    public async Task<(int Id, string Code)> MeetingAsync(
        int projectId, string? summary = "Ali raporu cumaya hazırlayacak. Yeni ekranın kapsamı onaylandı.",
        string? nextSteps = null)
    {
        await using var scope = _database.CreateScope(TenantId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
        var meeting = new Meeting
        {
            ProjectId = projectId,
            Code = $"TT-{Guid.NewGuid():N}"[..10],
            Type = MeetingType.Internal,
            Date = new DateOnly(2026, 12, 9),
            RecordedById = RequesterId,
            Participants = [new MeetingParticipant("Ali Veli", "Analist")],
            Agenda = "- Teslimat ekranı",
            Summary = summary,
            NextSteps = nextSteps,
        };
        db.Meetings.Add(meeting);
        await db.SaveChangesAsync();
        return (meeting.Id, meeting.Code);
    }

    /// <summary>The company's services in one scope, as the given user (the first user by default).</summary>
    public async Task<T> WithAsync<T>(
        Func<Services, Task<T>> action, FakeAgentClient? agent = null, RecordingNotificationService? notifications = null,
        int? userId = null, bool isAdmin = false, bool asWorker = false)
    {
        await using var scope = _database.CreateScope(TenantId);
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        // The worker queues with nobody signed in; only the scope says which company it is.
        var user = new TestUser(asWorker ? null : userId ?? RequesterId, TenantId, isTenantAdmin: isAdmin);
        agent ??= new FakeAgentClient();
        notifications ??= new RecordingNotificationService();
        var triage = new RequestTriageService(
            db, user, agent, notifications, TimeProvider.System, NullLogger<RequestTriageService>.Instance);
        var meetings = new MeetingActionsService(
            db, user, agent, notifications, TimeProvider.System, NullLogger<MeetingActionsService>.Instance);
        var runner = new AutomationRunner(
            db, scope.ServiceProvider.GetRequiredService<ITenantContext>(), agent, [triage, meetings], TimeProvider.System, NullLogger<AutomationRunner>.Instance);
        var automations = new AutomationService(db, user, agent, TimeProvider.System);
        return await action(new Services(db, runner, triage, meetings, automations));
    }

    public Task WithAsync(
        Func<Services, Task> action, FakeAgentClient? agent = null, RecordingNotificationService? notifications = null,
        int? userId = null, bool isAdmin = false, bool asWorker = false) =>
        WithAsync(async s => { await action(s); return true; }, agent, notifications, userId, isAdmin, asWorker);

    /// <summary>One pass of the worker: queues the new records and runs every pending run as the first user.</summary>
    public async Task RunAllAsync(FakeAgentClient agent, RecordingNotificationService? notifications = null)
    {
        await WithAsync(s => s.Runner.QueueAsync(CancellationToken.None), asWorker: true);
        var pending = await WithAsync(s => s.Runner.ListPendingAsync(20, CancellationToken.None), asWorker: true);
        foreach (var run in pending)
        {
            await WithAsync(s => s.Runner.RunAsync(run.Id, CancellationToken.None), agent, notifications, run.ActAsUserId);
        }
    }

    public async Task<AutomationRun> RunOfAsync(AutomationKind kind, int projectId, int? meetingId = null)
    {
        await using var scope = _database.CreateScope(TenantId);
        return await scope.ServiceProvider.GetRequiredService<IApplicationDbContext>().AutomationRuns.AsNoTracking()
            .SingleAsync(r => r.Kind == kind && r.ProjectId == projectId && r.MeetingId == meetingId);
    }

    public sealed record Services(
        IApplicationDbContext Db,
        AutomationRunner Runner,
        RequestTriageService Triage,
        MeetingActionsService Meetings,
        AutomationService Automations);
}
