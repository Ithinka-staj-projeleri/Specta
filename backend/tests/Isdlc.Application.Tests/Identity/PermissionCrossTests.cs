using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;
using Isdlc.Application.Identity.Dtos;
using Isdlc.Application.Projects;
using Isdlc.Application.Projects.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Projects;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Identity;

/// <summary>
/// Cross tests (PLANNING.md): Erva → Baran's A2, titles replaced with permissions. What A2's own tests leave between them:
/// a permission taken away, a new company's administrator who starts without any,
/// the permission rows across companies and an inactive user.
/// Rules: docs/configurability.md → Yetkiler.
/// </summary>
[Collection("Database")]
public class PermissionCrossTests(DatabaseFixture database)
{
    private const string Temporary = "Gecici-Parola-2026";

    private sealed class NoCache : IAccountStatusCache
    {
        public void Forget(int userId, int? tenantId) { }
    }

    /// <summary>Faz 8: closing a project needs Project Management (karar 17b); it stands in for the flow's steps here.</summary>
    private async Task<ProjectDto> CloseAsync(int userId, int projectId)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var user = new TestUser(userId);
        var service = new ProjectStatusService(
            db, user, new RecordingNotificationService(), new ProjectService(db, user, new RecordingNotificationService()));
        return await service.ChangeStatusAsync(projectId, new ChangeProjectStatusDto { Status = ProjectStatus.Closed }, default);
    }

    private async Task<T> AdminAsync<T>(int adminId, Func<IUserAdminService, Task<T>> action, int tenantId = Tenant.IthinkaId)
    {
        await using var scope = database.CreateScope(tenantId);
        var service = new UserAdminService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(adminId, tenantId, isTenantAdmin: true),
            scope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
            new NoCache(),
            TimeProvider.System, new NoPasswordLinks());
        return await action(service);
    }

    private static UpdateUserDto Keep(User user, List<Permission> permissions) => new()
    {
        FullName = user.FullName, Permissions = permissions, IsActive = user.IsActive, IsTenantAdmin = user.IsTenantAdmin,
    };

    // ---- A permission taken away ----

    [Fact]
    public async Task PermissionTakenAway_TheNextRequestIsRefused()
    {
        var admin = await TestUsers.CreateAsync(database, Temporary, permission: null, isTenantAdmin: true);
        var user = await TestUsers.CreateAsync(database, null, permission: Permission.ProjectManagement);
        var project = await TestProjects.CreateAsync(database);

        await AdminAsync(admin.Id, s => s.UpdateAsync(user.Id, Keep(user, []), default));

        var error = await Assert.ThrowsAsync<ForbiddenException>(() => CloseAsync(user.Id, project));
        Assert.Contains($"«{Permission.ProjectManagement.ToDisplayName()}» yetkisi gerekir. Şirket yöneticinizden isteyin: ", error.Message);
        Assert.Contains(admin.FullName, error.Message);
    }

    [Fact]
    public async Task InactiveUser_KeepsThePermissionRows_ButCannotAct()
    {
        var user = await TestUsers.CreateAsync(database, null, isActive: false, permission: Permission.ProjectManagement);
        var project = await TestProjects.CreateAsync(database);

        var error = await Assert.ThrowsAsync<ForbiddenException>(() => CloseAsync(user.Id, project));

        Assert.Equal("İşlem yapmak için giriş yapılmalıdır.", error.Message);
    }

    // ---- A new company's administrator ----

    [Fact]
    public async Task NewCompanyAdministrator_WithoutBoxes_OpensARequestAtOnce()
    {
        int tenantId;
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            var tenant = new Tenant { Code = $"capraz-{Guid.NewGuid():N}"[..20], Name = "Çapraz A.Ş.", CreatedAt = DateTime.UtcNow };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }


        var admin = await TestUsers.CreateAsync(database, Temporary, permission: null, tenantId: tenantId, isTenantAdmin: true,
            fullName: "Deniz Yönetici");

        async Task<ProjectDto> OpenAsync()
        {
            await using var scope = database.CreateScope(tenantId);
            var service = new ProjectService(
                scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
                new TestUser(admin.Id, tenantId), new RecordingNotificationService());
            return await service.CreateAsync(CreateProjectDtoTests.Valid() with { AssigneeIds = [admin.Id] }, default);
        }

        // The administrator has every permission, so the first one of a new company works at once and can be the analyst.
        var project = await OpenAsync();

        Assert.Equal("1", project.Code);
    }

    // ---- Permission rows across companies ----

    [Fact]
    public async Task PermissionRows_AreTheUsersCompanys_AndInvisibleToAnother()
    {
        var denemeUser = await TestUsers.CreateAsync(database, null, permission: Permission.Approval, tenantId: database.DenemeId);

        await using var ithinka = database.CreateScope();
        var ithinkaDb = ithinka.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Assert.False(await ithinkaDb.UserPermissions.AnyAsync(p => p.UserId == denemeUser.Id));
        Assert.Null(await ithinkaDb.LoadAccessAsync(denemeUser.Id, default));

        await using var deneme = database.CreateScope(database.DenemeId);
        var row = await deneme.ServiceProvider.GetRequiredService<IApplicationDbContext>().UserPermissions
            .SingleAsync(p => p.UserId == denemeUser.Id);
        Assert.Equal(database.DenemeId, row.TenantId);
        Assert.Equal(Permission.Approval, row.Permission);
    }

    [Fact]
    public async Task UserList_ByPermission_OnlyTheCompanysPeople()
    {
        var ithinkaAnalyst = await TestProjects.UserIdAsync(database, TestProjects.Analyst);
        var denemeAnalyst = await TestProjects.UserIdAsync(database, TestTenants.DenemeAnalyst, database.DenemeId);

        await using var scope = database.CreateScope(database.DenemeId);
        var analysts = await new UserService(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>())
            .ListActiveAsync(Permission.Analysis, default);

        Assert.Contains(analysts, u => u.Id == denemeAnalyst);
        Assert.DoesNotContain(analysts, u => u.Id == ithinkaAnalyst);
    }
}
