using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Projects;
using Isdlc.Application.Projects.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Projects;
using Isdlc.Application.WorkItems;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.WorkItems;

/// <summary>
/// Project templates on a real database, and a new project opened from one (docs/work-items.md → 3.8, 4.6).
/// Template names are unique within a company, so every template here gets a name no other test uses.
/// </summary>
[Collection("Database")]
public class ProjectTemplateServiceTests(DatabaseFixture database)
{
    private async Task<T> TemplatesAsync<T>(string email, bool isTenantAdmin, Func<IProjectTemplateService, Task<T>> action)
    {
        var userId = await TestProjects.UserIdAsync(database, email);
        await using var scope = database.CreateScope();
        return await action(new ProjectTemplateService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(userId, isTenantAdmin: isTenantAdmin)));
    }

    private Task<T> AsAdminAsync<T>(Func<IProjectTemplateService, Task<T>> action) =>
        TemplatesAsync(TestProjects.Manager, true, action);

    private async Task<ProjectDto> CreateProjectAsync(int? templateId)
    {
        var analystId = await TestProjects.UserIdAsync(database, TestProjects.Analyst);
        await using var scope = database.CreateScope();
        var service = new ProjectService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(analystId),
            new RecordingNotificationService());
        return await service.CreateAsync(
            CreateProjectDtoTests.Valid() with { Name = "Şablondan proje", AssigneeIds = [analystId], TemplateId = templateId },
            CancellationToken.None);
    }

    private static string UniqueName() => $"Şablon {Guid.NewGuid():N}"[..30];

    private static SaveProjectTemplateDto Template(int labelId, int inactiveLabelId) => new()
    {
        Name = UniqueName(),
        Description = "Yeni yazılım projesi",
        Content = new ProjectTemplateContentDto
        {
            Milestones = [new TemplateMilestoneDto { Key = "m1", Name = "Analiz" }, new TemplateMilestoneDto { Key = "m2", Name = "Geliştirme" }],
            WorkItems =
            [
                new TemplateWorkItemDto { Key = "w1", MilestoneKey = "m1", Title = "Talep alınır", LabelIds = [labelId, inactiveLabelId] },
                new TemplateWorkItemDto
                {
                    Key = "w2", MilestoneKey = "m1", Title = "Kapsam onaylanır", RequiresApproval = true,
                    Priority = WorkItemPriority.High,
                },
                new TemplateWorkItemDto { Key = "w3", MilestoneKey = "m2", Title = "Ekranlar geliştirilir" },
            ],
            Links = [new TemplateLinkDto { WorkItemKey = "w2", WaitsForKey = "w1" }, new TemplateLinkDto { WorkItemKey = "w3", WaitsForKey = "w2" }],
        },
    };

    [Fact]
    public async Task Create_NotAnAdministrator_IsForbidden()
    {
        var labelId = await TestWorkItems.CreateLabelAsync(database);

        await Assert.ThrowsAsync<ForbiddenException>(() => TemplatesAsync(TestProjects.Analyst, false,
            s => s.CreateAsync(Template(labelId, labelId), CancellationToken.None)));
    }

    [Fact]
    public async Task Create_NameTaken_IsAConflict()
    {
        var labelId = await TestWorkItems.CreateLabelAsync(database);
        var template = Template(labelId, labelId);
        await AsAdminAsync(s => s.CreateAsync(template, CancellationToken.None));

        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            AsAdminAsync(s => s.CreateAsync(template with { Name = $" {template.Name} " }, CancellationToken.None)));
        Assert.Equal(ProjectTemplateService.NameTaken, error.Message);
    }

    [Fact]
    public async Task Create_LinkToUnknownItem_ReturnsTheFieldError()
    {
        var labelId = await TestWorkItems.CreateLabelAsync(database);
        var template = Template(labelId, labelId);
        template.Content!.Links.Add(new TemplateLinkDto { WorkItemKey = "w1", WaitsForKey = "w9" });

        var error = await Assert.ThrowsAsync<FieldValidationException>(() =>
            AsAdminAsync(s => s.CreateAsync(template, CancellationToken.None)));
        Assert.Equal([ProjectTemplateRules.NoSuchWorkItem], error.Errors["content.links[2].waitsForKey"]);
    }

    [Fact]
    public async Task CreateAndList_ReturnsTheContentAndCounts()
    {
        var labelId = await TestWorkItems.CreateLabelAsync(database);
        var created = await AsAdminAsync(s => s.CreateAsync(Template(labelId, labelId), CancellationToken.None));

        var read = await TemplatesAsync(TestProjects.Developer, false, s => s.GetAsync(created.Id, CancellationToken.None));
        var listed = Assert.Single(
            await TemplatesAsync(TestProjects.Developer, false, s => s.ListAsync(true, CancellationToken.None)),
            t => t.Id == created.Id);

        Assert.Equal(["w1", "w2", "w3"], read.Content.WorkItems.Select(w => w.Key));
        Assert.Equal(WorkItemPriority.High, read.Content.WorkItems[1].Priority);
        Assert.Equal((2, 3), (listed.MilestoneCount, listed.WorkItemCount));
    }

    [Fact]
    public async Task CreateProject_FromTemplate_AddsMilestonesItemsActiveLabelsAndLinks()
    {
        var labelId = await TestWorkItems.CreateLabelAsync(database);
        var inactiveLabelId = await TestWorkItems.CreateLabelAsync(database, isActive: false);
        var template = await AsAdminAsync(s => s.CreateAsync(Template(labelId, inactiveLabelId), CancellationToken.None));

        var project = await CreateProjectAsync(template.Id);

        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var milestones = await db.Milestones.Where(m => m.ProjectId == project.Id).OrderBy(m => m.SortOrder).ToListAsync();
        var items = await db.WorkItems.Include(w => w.Labels).Where(w => w.ProjectId == project.Id).OrderBy(w => w.Code).ToListAsync();
        var links = await db.WorkItemDependencies.Where(d => d.ProjectId == project.Id).ToListAsync();

        Assert.Equal(["Analiz", "Geliştirme"], milestones.Select(m => m.Name));
        Assert.Equal(["GRV-001", "GRV-002", "GRV-003"], items.Select(w => w.Code));
        Assert.All(items, w => Assert.Equal(WorkItemStatus.Backlog, w.Status));
        Assert.Equal(milestones[1].Id, items[2].MilestoneId);
        Assert.True(items[1].RequiresApproval);
        Assert.Equal([labelId], items[0].Labels.Select(l => l.LabelId));
        Assert.Equal(
            [(items[1].Id, items[0].Id), (items[2].Id, items[1].Id)],
            links.Select(l => (l.WorkItemId, l.WaitsForId)).Order());
    }

    [Fact]
    public async Task CreateProject_InactiveTemplate_IsRefusedAndNothingIsSaved()
    {
        var labelId = await TestWorkItems.CreateLabelAsync(database);
        var template = await AsAdminAsync(s => s.CreateAsync(Template(labelId, labelId), CancellationToken.None));
        var form = Template(labelId, labelId) with { Name = template.Name, IsActive = false };
        await AsAdminAsync(s => s.UpdateAsync(template.Id, form, CancellationToken.None));

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => CreateProjectAsync(template.Id));

        Assert.Equal(["Seçilen proje şablonu bulunamadı ya da pasif."], error.Errors["templateId"]);
    }

    [Fact]
    public async Task CreateFromProject_CopiesTheProjectsMilestonesItemsAndLinks()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var milestoneId = await TestWorkItems.CreateMilestoneAsync(database, projectId, "Analiz");
        var first = await TestWorkItems.CreateAsync(database, projectId, "Talep alınır", milestoneId: milestoneId,
            assigneeIds: [await TestProjects.UserIdAsync(database, TestProjects.Developer)]);
        var second = await TestWorkItems.CreateAsync(database, projectId, "Kapsam onaylanır", status: WorkItemStatus.Done);
        await TestWorkItems.CreateAsync(database, projectId, "Vazgeçildi", status: WorkItemStatus.Canceled);
        await TestWorkItems.LinkAsync(database, second, first);

        var template = await AsAdminAsync(s => s.CreateFromProjectAsync(
            projectId, new TemplateFromProjectDto { Name = UniqueName() }, CancellationToken.None));

        Assert.Equal("Analiz", Assert.Single(template.Content.Milestones).Name);
        Assert.Equal(["Talep alınır", "Kapsam onaylanır"], template.Content.WorkItems.Select(w => w.Title));
        Assert.Equal(("m1", (string?)null), (template.Content.WorkItems[0].MilestoneKey, template.Content.WorkItems[1].MilestoneKey));
        var link = Assert.Single(template.Content.Links);
        Assert.Equal(("w2", "w1"), (link.WorkItemKey, link.WaitsForKey));
    }
}
