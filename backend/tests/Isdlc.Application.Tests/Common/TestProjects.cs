using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Common;

/// <summary>
/// Creates projects for tests that change data, so seed projects stay as they are (AGENTS.md → Bölüm 9).
/// Seed users: the e-mails in Isdlc.Infrastructure/Seed/users.json.
/// </summary>
public static class TestProjects
{
    public const string Analyst = "elif.yilmaz@isdlc.local";        // Analysis
    public const string Manager = "mert.kaya@isdlc.local";          // Approval, company administrator
    public const string ProjectManager = "ayse.demir@isdlc.local";  // ProjectManagement
    public const string Developer = "can.ozturk@isdlc.local";       // no permission that the work items rules ask for
    public const string Sales = "selin.koc@isdlc.local";

    /// <summary>
    /// A new project (Faz 8: there is no flow, so no step). Active (Devam Ediyor) by default, so it takes records; another
    /// status for the tests of read-only and finished projects. It is assigned to Elif Yılmaz; in another company
    /// (tenantId) to its first user with Analysis.
    /// </summary>
    public static async Task<int> CreateAsync(
        DatabaseFixture database, ProjectStatus status = ProjectStatus.Active,
        RequestSource source = RequestSource.Internal, int? level = null, ProjectKind kind = ProjectKind.Request,
        int? tenantId = null)
    {
        await using var scope = Scope(database, tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        var project = new Project
        {
            // Not a real Proje No, so the numbering of real requests is not affected.
            Code = $"T-{Guid.NewGuid():N}"[..14],
            Name = $"Test projesi ({status})",
            Description = "Test için oluşturuldu.",
            Kind = kind,
            Source = source,
            Assignees =
            [
                new ProjectAssignee
                {
                    UserId = tenantId is null
                        ? await UserIdAsync(database, Analyst)
                        : await FirstUserIdAsync(db, Permission.Analysis),
                },
            ],
            Level = level,
            Status = status,
        };

        db.Projects.Add(project);
        await db.SaveChangesAsync();
        return project.Id;
    }

    public static async Task<Project> GetAsync(DatabaseFixture database, int projectId)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await db.Projects.AsNoTracking().SingleAsync(p => p.Id == projectId);
    }

    /// <summary>Makes the project's assignees exactly these people (none: nobody assigned), directly in the database.</summary>
    public static async Task SetAssigneesAsync(DatabaseFixture database, int projectId, params int[] userIds)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        db.ProjectAssignees.RemoveRange(await db.ProjectAssignees.Where(a => a.ProjectId == projectId).ToListAsync());
        db.ProjectAssignees.AddRange(userIds.Select(id => new ProjectAssignee { ProjectId = projectId, UserId = id }));
        await db.SaveChangesAsync();
    }

    /// <summary>The project's assignees' ids, in id order.</summary>
    public static async Task<List<int>> AssigneeIdsAsync(DatabaseFixture database, int projectId)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await db.ProjectAssignees.Where(a => a.ProjectId == projectId).Select(a => a.UserId).OrderBy(id => id)
            .ToListAsync();
    }

    /// <summary>Sets the project's status directly, for a test that needs a project in a given status.</summary>
    public static async Task SetStatusAsync(DatabaseFixture database, int projectId, ProjectStatus status)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var project = await db.Projects.SingleAsync(p => p.Id == projectId);
        project.Status = status;
        await db.SaveChangesAsync();
    }

    /// <summary>A user by e-mail; a user of another company is found only with its tenantId (the query filter).</summary>
    public static async Task<int> UserIdAsync(DatabaseFixture database, string email, int? tenantId = null)
    {
        await using var scope = Scope(database, tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await db.Users.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
    }

    private static AsyncServiceScope Scope(DatabaseFixture database, int? tenantId) =>
        tenantId is { } id ? database.CreateScope(id) : database.CreateScope();

    private static Task<int> FirstUserIdAsync(IApplicationDbContext db, Permission permission) =>
        db.Users.Where(u => u.IsActive && u.Permissions.Any(p => p.Permission == permission))
            .OrderBy(u => u.Id).Select(u => u.Id).FirstAsync();

    /// <summary>A seed project by its code (read-only use).</summary>
    public static async Task<int> SeedProjectIdAsync(DatabaseFixture database, string code)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await db.Projects.Where(p => p.Code == code).Select(p => p.Id).SingleAsync();
    }
}
