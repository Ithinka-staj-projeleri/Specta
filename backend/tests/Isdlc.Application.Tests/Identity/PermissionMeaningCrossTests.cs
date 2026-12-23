using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;
using Isdlc.Application.Identity.Dtos;
using Isdlc.Application.Projects;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Projects;
using Isdlc.Application.WorkItems;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Tenants;
using Isdlc.Domain.WorkItems;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Identity;

/// <summary>
/// Cross tests of Faz 8 · B9 (Baran's work, written by Erva): the three permissions mean what the contract's table says,
/// end to end through the services. Each seed user has one permission, Can none (docs/work-items.md → 3.7 Kim ne
/// yapabilir; plan kararlar 18–22). The permission names and messages are in PermissionTests.
/// </summary>
[Collection("Database")]
public class PermissionMeaningCrossTests(DatabaseFixture database)
{
    private sealed class NoCache : IAccountStatusCache
    {
        public void Forget(int userId, int? tenantId) { }
    }

    public static TheoryData<string, string, bool> Table => new()
    {
        // Open to everyone (karar 22).
        { TestProjects.Developer, "AddWorkItem", true },
        { TestProjects.Developer, "StartWorkItem", true },
        { TestProjects.Developer, "AssignAndLabel", true },
        { TestProjects.Developer, "CompleteWorkItem", true },
        // Analiz: opening a request (karar 19).
        { TestProjects.Analyst, "OpenRequest", true },
        { TestProjects.Developer, "OpenRequest", false },
        { TestProjects.ProjectManager, "OpenRequest", false },
        // Mert Kaya is the company administrator: every permission whatever the boxes hold (PermissionRules).
        { TestProjects.Manager, "OpenRequest", true },
        // Proje Yönetimi: milestones and waiting links (karar 20, 7b).
        { TestProjects.ProjectManager, "AddMilestone", true },
        { TestProjects.Developer, "AddMilestone", false },
        { TestProjects.Analyst, "AddMilestone", false },
        { TestProjects.Manager, "AddMilestone", true },
        { TestProjects.ProjectManager, "LinkWorkItems", true },
        { TestProjects.Developer, "LinkWorkItems", false },
        { TestProjects.Manager, "LinkWorkItems", true },
        // Onay: the "Onay gerekir" mark and completing a marked item (karar 21).
        { TestProjects.Manager, "CompleteApprovalItem", true },
        { TestProjects.Developer, "CompleteApprovalItem", false },
        { TestProjects.ProjectManager, "CompleteApprovalItem", false },
        { TestProjects.Analyst, "CompleteApprovalItem", false },
        { TestProjects.Manager, "SetApprovalFlag", true },
        { TestProjects.Developer, "SetApprovalFlag", false },
        { TestProjects.ProjectManager, "SetApprovalFlag", false },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public async Task Work_IsAllowedExactlyByThePermissionTheContractNames(string email, string work, bool allowed)
    {
        var projectId = await TestProjects.CreateAsync(database);
        var action = await PrepareAsync(email, work, projectId);

        if (allowed)
        {
            await action();
        }
        else
        {
            var error = await Assert.ThrowsAsync<ForbiddenException>(action);
            Assert.Contains("Şirket yöneticinizden isteyin", error.Message);
        }
    }

    /// <summary>Sets up what the work needs (as Elif, through the database) and returns the call made as the user.</summary>
    private async Task<Func<Task>> PrepareAsync(string email, string work, int projectId)
    {
        var userId = await TestProjects.UserIdAsync(database, email);
        var developerId = await TestProjects.UserIdAsync(database, TestProjects.Developer);

        switch (work)
        {
            case "AddWorkItem":
                return () => WorkItemsAsync(userId, s => s.CreateAsync(projectId, new SaveWorkItemDto { Title = "Ekran çizilir" }, default));
            case "StartWorkItem":
            {
                var itemId = await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.Todo);
                return () => FormAsync(userId, projectId, itemId, form => form with { Status = WorkItemStatus.InProgress });
            }
            case "AssignAndLabel":
            {
                var itemId = await TestWorkItems.CreateAsync(database, projectId);
                var labelId = await TestWorkItems.CreateLabelAsync(database);
                return () => FormAsync(userId, projectId, itemId, form => form with { AssigneeIds = [developerId], LabelIds = [labelId] });
            }
            case "CompleteWorkItem":
            {
                var itemId = await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.InReview);
                return () => FormAsync(userId, projectId, itemId, form => form with { Status = WorkItemStatus.Done });
            }
            case "CompleteApprovalItem":
            {
                var itemId = await TestWorkItems.CreateAsync(
                    database, projectId, status: WorkItemStatus.InReview, requiresApproval: true);
                return () => FormAsync(userId, projectId, itemId, form => form with { Status = WorkItemStatus.Done });
            }
            case "SetApprovalFlag":
            {
                var itemId = await TestWorkItems.CreateAsync(database, projectId);
                return () => FormAsync(userId, projectId, itemId, form => form with { RequiresApproval = true });
            }
            case "AddMilestone":
                return () => MilestonesAsync(userId, s => s.CreateAsync(projectId, new SaveMilestoneDto { Name = "Analiz" }, default));
            case "LinkWorkItems":
            {
                var first = await TestWorkItems.CreateAsync(database, projectId);
                var second = await TestWorkItems.CreateAsync(database, projectId);
                return () => WorkItemsAsync(userId, async s =>
                {
                    await s.AddWaitsForAsync(projectId, second, new AddWaitsForDto { WaitsForId = first }, default);
                    return true;
                });
            }
            case "OpenRequest":
            {
                var analystId = await TestProjects.UserIdAsync(database, TestProjects.Analyst);
                return () => ProjectsAsync(userId, s => s.CreateAsync(
                    CreateProjectDtoTests.Valid() with { Name = "Yetki deneme talebi", AssigneeIds = [analystId] }, default));
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(work), work, null);
        }
    }

    // ---- The user form keeps only the three permissions ----

    [Theory]
    [InlineData(3)] // Faz 7's Sales
    [InlineData(4)] // Development
    [InlineData(5)] // Testing
    public async Task UserForm_APermissionOutsideTheThree_IsRefused(int value)
    {
        var admin = await TestUsers.CreateAsync(database, "Gecici-Parola-2026", isTenantAdmin: true);
        // The API's enum converter reads a number too, so a client can send [3] for a value the enum no longer has.
        var request = new CreateUserDto
        {
            FullName = "Eski Yetkili",
            Email = $"eski.{Guid.NewGuid():N}@isdlc.local",
            Permissions = [(Permission)value],
            TemporaryPassword = "Gecici-Parola-2026",
        };

        // CreateUserDto: "An unknown value is a 400."
        var created = await Assert.ThrowsAsync<FieldValidationException>(() =>
            UserAdminAsync(admin.Id, s => s.CreateAsync(request, default)));
        Assert.Equal([UserAdminRules.UnknownPermission], created.Errors["permissions"]);

        // The edit form goes through the same rule.
        var user = await TestUsers.CreateAsync(database, "Gecici-Parola-2026");
        var edited = await Assert.ThrowsAsync<FieldValidationException>(() => UserAdminAsync(admin.Id, s => s.UpdateAsync(
            user.Id, new UpdateUserDto { FullName = user.FullName, Permissions = [Permission.Analysis, (Permission)value] }, default)));
        Assert.Equal([UserAdminRules.UnknownPermission], edited.Errors["permissions"]);
    }

    private async Task<T> WorkItemsAsync<T>(int userId, Func<IWorkItemService, Task<T>> action)
    {
        await using var scope = database.CreateScope();
        return await action(new WorkItemService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(userId),
            new RecordingNotificationService(), TimeProvider.System));
    }

    /// <summary>The work item form as the screen sends it: everything as it is, with the change.</summary>
    private Task<WorkItemDto> FormAsync(int userId, int projectId, int itemId, Func<SaveWorkItemDto, SaveWorkItemDto> change) =>
        WorkItemsAsync(userId, async s =>
        {
            var item = await s.GetAsync(projectId, itemId, default);
            var form = new SaveWorkItemDto
            {
                Title = item.Title,
                Description = item.Description,
                MilestoneId = item.MilestoneId,
                Priority = item.Priority,
                DueDate = item.DueDate,
                AssigneeIds = item.Assignees.Select(a => a.Id).ToList(),
                LabelIds = item.Labels.Select(l => l.Id).ToList(),
                RequiresApproval = item.RequiresApproval,
                Status = item.Status,
            };
            return await s.UpdateAsync(projectId, itemId, change(form), default);
        });

    private async Task<T> MilestonesAsync<T>(int userId, Func<IMilestoneService, Task<T>> action)
    {
        await using var scope = database.CreateScope();
        return await action(new MilestoneService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(userId)));
    }

    private async Task<T> ProjectsAsync<T>(int userId, Func<IProjectService, Task<T>> action)
    {
        await using var scope = database.CreateScope();
        return await action(new ProjectService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(userId),
            new RecordingNotificationService()));
    }

    private async Task<T> UserAdminAsync<T>(int adminId, Func<IUserAdminService, Task<T>> action)
    {
        await using var scope = database.CreateScope(Tenant.IthinkaId);
        return await action(new UserAdminService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(adminId, Tenant.IthinkaId, isTenantAdmin: true),
            scope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
            new NoCache(),
            TimeProvider.System, new NoPasswordLinks()));
    }
}
