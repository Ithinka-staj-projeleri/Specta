using System.ComponentModel.DataAnnotations;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Dashboard;
using Isdlc.Application.Dashboard.Dtos;
using Isdlc.Application.Identity;
using Isdlc.Application.Identity.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Identity;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.WorkItems;
using Isdlc.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Identity;

/// <summary>
/// Kişi profili and the owner selector (Faz 5 · F9) on a real database. Each test uses its own users and projects,
/// so seed users are never changed. Expectations: docs/users-api.md
/// </summary>
[Collection("Database")]
public class UserProfileServiceTests(DatabaseFixture database)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<T> WithServiceAsync<T>(int? signedInUserId, Func<UserProfileService, Task<T>> action)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var service = new UserProfileService(
            db, new TestUser(signedInUserId), TimeProvider.System, new TeamWorkloadService(db, TimeProvider.System));
        return await action(service);
    }

    private Task<UserProfileDto> GetAsync(int userId) =>
        WithServiceAsync(null, s => s.GetAsync(userId, CancellationToken.None));

    private async Task<TeamMemberWorkloadDto> WorkloadRowAsync(int userId)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var rows = await new TeamWorkloadService(db, TimeProvider.System).GetAsync(CancellationToken.None);
        return rows.Single(r => r.User.Id == userId);
    }

    /// <summary>A new active project at the step, with the given analyst (null: nobody assigned).</summary>
    private async Task<int> NewProjectAsync(int? analystId, ProjectStatus status = ProjectStatus.Active)
    {
        var projectId = await TestProjects.CreateAsync(database, status);
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var project = await db.Projects.SingleAsync(p => p.Id == projectId);
        project.OwnerId = analystId;
        await db.SaveChangesAsync();
        return projectId;
    }

    private async Task<int> AddOpenIssueAsync(
        int projectId, string code, int ownerUserId, DateOnly? dueDate, OpenIssueStatus status = OpenIssueStatus.Open)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var issue = new OpenIssue
        {
            ProjectId = projectId,
            Code = code,
            Type = OpenIssueType.Action,
            Title = $"Konu {code}",
            OwnerUserId = ownerUserId,
            DueDate = dueDate,
            Status = status,
            ClosedAt = status == OpenIssueStatus.Closed ? DateTime.UtcNow : null,
        };
        db.OpenIssues.Add(issue);
        await db.SaveChangesAsync();
        return issue.Id;
    }

    private async Task SetProfileAsync(int userId, string? expertise, string? note)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        user.Expertise = expertise;
        user.WorkingNote = note;
        await db.SaveChangesAsync();
    }

    // ---- Get ----

    [Fact]
    public async Task Get_UnknownUser_ThrowsNotFound()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => GetAsync(int.MaxValue));
    }

    [Fact]
    public async Task Get_ReturnsUserFieldsAndProfile()
    {
        var user = await TestUsers.CreateAsync(database, password: null, permission: Permission.Approval);
        await SetProfileAsync(user.Id, "Performans testi, Otomasyon", "Sabahları toplantıya girmiyorum.");

        var profile = await GetAsync(user.Id);

        Assert.Equal(user.FullName, profile.FullName);
        Assert.Equal(user.Email, profile.Email);
        Assert.Equal([Permission.Approval], profile.Permissions);
        Assert.True(profile.IsActive);
        Assert.Equal("Performans testi, Otomasyon", profile.Expertise);
        Assert.Equal("Sabahları toplantıya girmiyorum.", profile.WorkingNote);
    }

    [Fact]
    public async Task Get_OpenIssues_OnlyNotClosedOnActiveProjects_OverdueFirst()
    {
        var owner = await TestUsers.CreateAsync(database, password: null);
        var active = await NewProjectAsync(analystId: null);
        var closedProject = await NewProjectAsync(analystId: null, status: ProjectStatus.Closed);

        var later = await AddOpenIssueAsync(active, "AK-001", owner.Id, Today.AddDays(5));
        var overdue = await AddOpenIssueAsync(active, "AK-002", owner.Id, Today.AddDays(-2));
        await AddOpenIssueAsync(active, "AK-003", owner.Id, null, OpenIssueStatus.Closed);
        await AddOpenIssueAsync(closedProject, "AK-001", owner.Id, null);

        var profile = await GetAsync(owner.Id);

        Assert.Equal(2, profile.OpenIssues.TotalCount);
        Assert.Equal([overdue, later], profile.OpenIssues.Items.Select(i => i.Id));
        Assert.True(profile.OpenIssues.Items[0].IsOverdue);
    }

    [Fact]
    public async Task Get_ActiveUser_WorkloadIsTheTeamWorkloadRow()
    {
        var analyst = await TestUsers.CreateAsync(database, password: null, permission: Permission.Analysis);
        var projectId = await NewProjectAsync(analyst.Id);
        await AddOpenIssueAsync(projectId, "AK-001", analyst.Id, Today.AddDays(-1));
        await AddOpenIssueAsync(projectId, "AK-002", analyst.Id, null);
        await TestWorkItems.CreateAsync(database, projectId, assigneeIds: [analyst.Id]);

        var profile = await GetAsync(analyst.Id);
        var row = await WorkloadRowAsync(analyst.Id);

        Assert.Equal(
            new UserWorkloadCountsDto(row.OpenIssues, row.OverdueOpenIssues, row.OpenWorkItems, row.OverdueWorkItems),
            profile.Workload);
        Assert.Equal(2, profile.Workload!.OpenIssues);
        Assert.Equal(1, profile.Workload.OverdueOpenIssues);
        // The lists' totals are the same numbers (P5).
        Assert.Equal(row.OpenIssues, profile.OpenIssues.TotalCount);
        Assert.Equal((1, row.OpenWorkItems), (profile.WorkItems.TotalCount, profile.WorkItems.TotalCount));
    }

    [Fact]
    public async Task Get_WorkItems_OnlyTheOnesThePersonIsAssignedTo()
    {
        var analyst = await TestUsers.CreateAsync(database, password: null, permission: Permission.Analysis);
        var other = await TestUsers.CreateAsync(database, password: null, permission: Permission.Analysis);
        var projectId = await NewProjectAsync(analyst.Id);
        var mine = await TestWorkItems.CreateAsync(database, projectId, "Benim", assigneeIds: [analyst.Id]);
        var theirs = await TestWorkItems.CreateAsync(database, projectId, "Onun", assigneeIds: [other.Id]);

        var profile = await GetAsync(analyst.Id);

        Assert.Equal(mine, Assert.Single(profile.WorkItems.Items).Id);
        Assert.DoesNotContain((await GetAsync(other.Id)).WorkItems.Items, x => x.Id == mine);
        Assert.Contains((await GetAsync(other.Id)).WorkItems.Items, x => x.Id == theirs);
    }

    [Fact]
    public async Task Get_InactiveUser_HasNoWorkloadOrWorkItems_ButKeepsOpenIssues()
    {
        var user = await TestUsers.CreateAsync(database, password: null, permission: Permission.Approval);
        var projectId = await NewProjectAsync(analystId: null);
        var issueId = await AddOpenIssueAsync(projectId, "AK-001", user.Id, null);
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            (await db.Users.SingleAsync(u => u.Id == user.Id)).IsActive = false;
            await db.SaveChangesAsync();
        }

        var profile = await GetAsync(user.Id);

        Assert.False(profile.IsActive);
        Assert.Null(profile.Workload);
        Assert.Equal(0, profile.WorkItems.TotalCount);
        Assert.Empty(profile.WorkItems.Items);
        Assert.Equal(issueId, Assert.Single(profile.OpenIssues.Items).Id);
    }

    // ---- Update mine ----

    [Fact]
    public async Task UpdateMine_SavesTrimmedValues_AndEmptyAsNull()
    {
        var user = await TestUsers.CreateAsync(database, password: null);
        await SetProfileAsync(user.Id, "Eski", "Eski not");

        var profile = await WithServiceAsync(user.Id, s => s.UpdateMineAsync(
            new UpdateMyProfileDto { Expertise = "  SQL, Raporlama  ", WorkingNote = "   " }, CancellationToken.None));

        Assert.Equal("SQL, Raporlama", profile.Expertise);
        Assert.Null(profile.WorkingNote);
        var saved = await GetAsync(user.Id);
        Assert.Equal("SQL, Raporlama", saved.Expertise);
        Assert.Null(saved.WorkingNote);
    }

    [Fact]
    public async Task UpdateMine_ChangesOnlyTheSignedInUser()
    {
        var me = await TestUsers.CreateAsync(database, password: null);
        var other = await TestUsers.CreateAsync(database, password: null);
        await SetProfileAsync(other.Id, "Başkasının uzmanlığı", null);

        await WithServiceAsync(me.Id, s => s.UpdateMineAsync(
            new UpdateMyProfileDto { Expertise = "Benim" }, CancellationToken.None));

        Assert.Equal("Benim", (await GetAsync(me.Id)).Expertise);
        Assert.Equal("Başkasının uzmanlığı", (await GetAsync(other.Id)).Expertise);
    }

    [Fact]
    public async Task UpdateMine_NotSignedIn_ThrowsForbidden()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => WithServiceAsync(null, s => s.UpdateMineAsync(
            new UpdateMyProfileDto { Expertise = "SQL" }, CancellationToken.None)));
    }

    [Fact]
    public void UpdateDto_TooLongValues_ReturnsErrorOnEachField()
    {
        var dto = new UpdateMyProfileDto
        {
            Expertise = new string('a', UserProfileLimits.Expertise + 1),
            WorkingNote = new string('a', UserProfileLimits.WorkingNote + 1),
        };
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(dto, new ValidationContext(dto), results, validateAllProperties: true);

        Assert.Equal(2, results.Count);
        Assert.Contains(results, r => r.MemberNames.Contains(nameof(UpdateMyProfileDto.Expertise)));
        Assert.Contains(results, r => r.MemberNames.Contains(nameof(UpdateMyProfileDto.WorkingNote)));
    }

    // ---- Owner selector ----

    [Fact]
    public async Task ListWorkload_ActiveUsersOnly_ByName_WithExpertiseAndTheWorkloadNumbers()
    {
        var owner = await TestUsers.CreateAsync(database, password: null);
        var inactive = await TestUsers.CreateAsync(database, password: null, isActive: false);
        await SetProfileAsync(owner.Id, "Entegrasyon", null);
        var projectId = await NewProjectAsync(analystId: null);
        await AddOpenIssueAsync(projectId, "AK-001", owner.Id, Today.AddDays(-3));

        var list = await WithServiceAsync(null, s => s.ListWorkloadAsync(CancellationToken.None));

        Assert.DoesNotContain(list, u => u.Id == inactive.Id);
        var item = Assert.Single(list, u => u.Id == owner.Id);
        Assert.Equal("Entegrasyon", item.Expertise);
        Assert.Equal(1, item.OpenIssues);
        Assert.Equal(1, item.OverdueOpenIssues);

        var names = list.Select(u => u.FullName).ToList();
        Assert.Equal(names.OrderBy(n => n, StringComparer.Create(new("tr-TR"), ignoreCase: true)), names);
    }

    // ---- Cross tests (PLANNING.md): Erva → Baran's modules ----

    [Fact]
    public async Task Get_MoreThanTenOpenIssues_ListsTenAndTheTotalIsTheWorkloadNumber()
    {
        // P5: at most 10 rows, and the total is the same number as the workload.
        var owner = await TestUsers.CreateAsync(database, password: null);
        var projectId = await NewProjectAsync(analystId: null);
        for (var i = 1; i <= 12; i++)
        {
            await AddOpenIssueAsync(projectId, $"AK-{i:000}", owner.Id, Today.AddDays(i));
        }

        var profile = await GetAsync(owner.Id);

        Assert.Equal(10, profile.OpenIssues.Items.Count);
        Assert.Equal(12, profile.OpenIssues.TotalCount);
        Assert.Equal(12, profile.Workload!.OpenIssues);
    }

    [Fact]
    public async Task Get_OpenIssues_OnlyTheOnesOwnedAsAUserOnAnActiveProject()
    {
        // P5: an issue owned by name (not as a user) or on a postponed or closed project is not the person's work.
        var owner = await TestUsers.CreateAsync(database, password: null);
        var active = await NewProjectAsync(analystId: null);
        var postponed = await NewProjectAsync(analystId: null, ProjectStatus.Postponed);
        var closed = await NewProjectAsync(analystId: null, ProjectStatus.Closed);
        var counted = await AddOpenIssueAsync(active, "AK-001", owner.Id, null);
        await AddOpenIssueAsync(postponed, "AK-001", owner.Id, null);
        await AddOpenIssueAsync(closed, "AK-001", owner.Id, null);
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            db.OpenIssues.Add(new OpenIssue
            {
                ProjectId = active, Code = "AK-002", Type = OpenIssueType.Action, Title = "Adıyla atanmış",
                OwnerName = owner.FullName,
            });
            await db.SaveChangesAsync();
        }

        var profile = await GetAsync(owner.Id);

        Assert.Equal(counted, Assert.Single(profile.OpenIssues.Items).Id);
        Assert.Equal(1, profile.Workload!.OpenIssues);
    }

    [Fact]
    public async Task Get_UserOfAnotherCompany_ThrowsNotFound()
    {
        // Faz 6: a profile of Deneme's user does not open for Ithinka.
        var denemeUser = await TestUsers.CreateAsync(database, password: null, tenantId: database.DenemeId);

        await Assert.ThrowsAsync<NotFoundException>(() => GetAsync(denemeUser.Id));
    }

    [Fact]
    public async Task ListWorkload_DoesNotListAnotherCompanysUsers()
    {
        var denemeUser = await TestUsers.CreateAsync(database, password: null, tenantId: database.DenemeId);

        var list = await WithServiceAsync(null, s => s.ListWorkloadAsync(CancellationToken.None));

        Assert.DoesNotContain(list, u => u.Id == denemeUser.Id);
        Assert.DoesNotContain(list, u => u.FullName.StartsWith("Deniz Analist"));
    }

    [Fact]
    public async Task ListWorkload_NamesInTurkishOrder()
    {
        // P7: C before Ç, I (ı) before İ; a plain ordinal sort would put Ç and İ after Z.
        var prefix = $"Qx{Guid.NewGuid():N}"[..8];
        foreach (var name in new[] { "İnci", "Çağla", "Irmak", "Cem" })
        {
            await TestUsers.CreateAsync(database, password: null, fullName: $"{prefix} {name}");
        }

        var list = await WithServiceAsync(null, s => s.ListWorkloadAsync(CancellationToken.None));

        var ours = list.Where(u => u.FullName.StartsWith(prefix)).Select(u => u.FullName[(prefix.Length + 1)..]);
        Assert.Equal(new[] { "Cem", "Çağla", "Irmak", "İnci" }, ours);
    }
}
