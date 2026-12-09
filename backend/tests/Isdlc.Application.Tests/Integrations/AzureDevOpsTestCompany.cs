using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Integrations;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Integrations;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Tenants;
using Isdlc.Domain.WorkItems;
using Isdlc.Infrastructure.Integrations;
using Isdlc.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Integrations;

/// <summary>
/// A company of its own for one Azure DevOps test: an administrator (who also saved the connection), a member without
/// permissions, a project and an active connection to the fake Azure. Ithinka and Deneme never get a connection.
/// </summary>
public sealed class AzureDevOpsTestCompany
{
    public const string OrganizationUrl = "https://dev.azure.com/ornek";
    public const string Token = "pat-ornek-anahtar-1234";

    public static readonly ISecretProtector Secrets = new DataProtectionSecretProtector(new EphemeralDataProtectionProvider());

    private readonly DatabaseFixture _database;

    private AzureDevOpsTestCompany(DatabaseFixture database, int tenantId, User admin, User member, int projectId)
    {
        _database = database;
        TenantId = tenantId;
        Admin = admin;
        Member = member;
        ProjectId = projectId;
    }

    public int TenantId { get; }

    public User Admin { get; }

    public User Member { get; }

    public int ProjectId { get; }

    public FakeAzureDevOpsClient Azure { get; } = new();

    /// <summary>Notifications sent by the synchronization (pulling sends what a change from the screen sends).</summary>
    public RecordingNotificationService Notifications { get; } = new();

    public ICurrentUserService AdminUser => new TestUser(Admin.Id, TenantId, isTenantAdmin: true);

    public ICurrentUserService MemberUser => new TestUser(Member.Id, TenantId);

    public static async Task<AzureDevOpsTestCompany> OpenAsync(DatabaseFixture database, bool connected = true)
    {
        int tenantId;
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            var tenant = new Tenant { Code = $"ado-{Guid.NewGuid():N}"[..20], Name = "Azure A.Ş.", CreatedAt = DateTime.UtcNow };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var admin = await TestUsers.CreateAsync(
            database, null, permission: Permission.Analysis, tenantId: tenantId, isTenantAdmin: true);
        var member = await TestUsers.CreateAsync(database, null, tenantId: tenantId);
        var projectId = await TestProjects.CreateAsync(database, tenantId: tenantId);

        if (connected)
        {
            await using var scope = database.CreateScope(tenantId);
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            db.AzureDevOpsConnections.Add(new AzureDevOpsConnection
            {
                OrganizationUrl = OrganizationUrl,
                EncryptedToken = Secrets.Protect(Token),
                TokenHint = AzureDevOpsRules.TokenHint(Token),
                ActorUserId = admin.Id,
            });
            await db.SaveChangesAsync();
        }

        return new AzureDevOpsTestCompany(database, tenantId, admin, member, projectId);
    }

    /// <summary>Runs the project service as the given user (the administrator by default) in a scope of this company.</summary>
    public async Task<T> ProjectsAsync<T>(Func<AzureDevOpsProjectService, Task<T>> action, ICurrentUserService? user = null)
    {
        await using var scope = _database.CreateScope(TenantId);
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await action(new AzureDevOpsProjectService(
            db, user ?? AdminUser, Secrets, Azure, new AzureDevOpsSyncService(db, Secrets, Azure, Notifications)));
    }

    public Task ProjectsAsync(Func<AzureDevOpsProjectService, Task> action, ICurrentUserService? user = null) =>
        ProjectsAsync<bool>(async s => { await action(s); return true; }, user);

    /// <summary>One run of the background sending for this company.</summary>
    public async Task<AzureDevOpsPushSummary> PushAsync()
    {
        await using var scope = _database.CreateScope(TenantId);
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await new AzureDevOpsSyncService(db, Secrets, Azure, Notifications).PushPendingAsync(null, null, CancellationToken.None);
    }

    /// <summary>One run of the background pulling for this company, as the connection's administrator.</summary>
    public async Task<AzureDevOpsPullSummary> PullAsync(int? projectId = null)
    {
        await using var scope = _database.CreateScope(TenantId);
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await new AzureDevOpsSyncService(db, Secrets, Azure, Notifications).PullAsync(projectId, CancellationToken.None);
    }

    /// <summary>A task opened in Specta and already sent to Azure; returns its id and Azure number.</summary>
    public async Task<(int WorkItemId, int ExternalId)> CreateSentWorkItemAsync(
        string title = "Kapsam onaylanır", WorkItemStatus status = WorkItemStatus.Backlog, bool requiresApproval = false)
    {
        var id = await TestWorkItems.CreateAsync(
            _database, ProjectId, title, status, requiresApproval: requiresApproval, tenantId: TenantId);
        await PushAsync();
        return (id, (await WorkItemLinkAsync(id))!.ExternalId!.Value);
    }

    public async Task<WorkItem> WorkItemAsync(int workItemId)
    {
        await using var scope = _database.CreateScope(TenantId);
        return await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().WorkItems
            .AsNoTracking().Include(w => w.Assignees).SingleAsync(w => w.Id == workItemId);
    }

    /// <summary>Links the project to the fake Agile project (User Story) or Basic project (Task), straight in the database.</summary>
    public async Task LinkAsync(bool agile = true, int? projectId = null, string? workItemType = null)
    {
        await using var scope = _database.CreateScope(TenantId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
        db.AzureDevOpsProjectLinks.Add(new AzureDevOpsProjectLink
        {
            ProjectId = projectId ?? ProjectId,
            AzureProjectId = agile ? FakeAzureDevOpsClient.AgileProjectId : FakeAzureDevOpsClient.BasicProjectId,
            AzureProjectName = agile ? "Agile Proje" : "Basic Proje",
            WorkItemType = workItemType ?? (agile ? FakeAzureDevOpsClient.AgileStory.Name : FakeAzureDevOpsClient.BasicTask.Name),
        });
        await db.SaveChangesAsync();
    }

    public Task<int> CreateWorkItemAsync(
        string title = "Kapsam onaylanır", WorkItemStatus status = WorkItemStatus.Backlog, IReadOnlyCollection<int>? assigneeIds = null) =>
        TestWorkItems.CreateAsync(_database, ProjectId, title, status, assigneeIds: assigneeIds, tenantId: TenantId);

    /// <summary>Changes a work item the way any service would: through the DbContext, so the interceptor sees it.</summary>
    public async Task ChangeWorkItemAsync(int workItemId, Action<WorkItem> change)
    {
        await using var scope = _database.CreateScope(TenantId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
        change(await db.WorkItems.Include(w => w.Assignees).SingleAsync(w => w.Id == workItemId));
        await db.SaveChangesAsync();
    }

    /// <summary>Removes every assignee the way the work item service does (the rows are deleted).</summary>
    public async Task RemoveAssigneesAsync(int workItemId)
    {
        await using var scope = _database.CreateScope(TenantId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
        db.WorkItemAssignees.RemoveRange(await db.WorkItemAssignees.Where(a => a.WorkItemId == workItemId).ToListAsync());
        await db.SaveChangesAsync();
    }

    public async Task SetProjectStatusAsync(ProjectStatus status)
    {
        await using var scope = _database.CreateScope(TenantId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
        (await db.Projects.SingleAsync(p => p.Id == ProjectId)).Status = status;
        await db.SaveChangesAsync();
    }

    public async Task<AzureDevOpsWorkItemLink?> WorkItemLinkAsync(int workItemId)
    {
        await using var scope = _database.CreateScope(TenantId);
        return await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>()
            .AzureDevOpsWorkItemLinks.AsNoTracking().SingleOrDefaultAsync(l => l.WorkItemId == workItemId);
    }

    public async Task<AzureDevOpsConnection> ConnectionAsync()
    {
        await using var scope = _database.CreateScope(TenantId);
        return await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>()
            .AzureDevOpsConnections.AsNoTracking().SingleAsync();
    }
}
