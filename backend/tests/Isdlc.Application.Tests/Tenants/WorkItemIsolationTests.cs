using System.Text;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Projects;
using Isdlc.Application.Search;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Projects;
using Isdlc.Application.WorkItems;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Tenants;
using Isdlc.Domain.WorkItems;
using Isdlc.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Tenants;

/// <summary>
/// The records of Faz 8 across companies (B10; docs/work-items.md → 12): Ithinka's work items, milestones, labels,
/// project templates and attachments cannot be listed, read, changed, linked or downloaded by Deneme A.Ş., and an id of
/// Ithinka's sent from Deneme is treated as unknown. Every test creates its own records.
/// Cross test (PLANNING.md): Dide → Erva's modules.
/// </summary>
[Collection("Database")]
public sealed class WorkItemIsolationTests(DatabaseFixture database) : IDisposable
{
    private static readonly PageRequest FirstPage = new() { Page = 1, PageSize = 100 };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "isdlc-isolation-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    // ---- The services as a user of one company ----

    /// <summary>The scope, the context and the signed-in user of a company; Ithinka when tenantId is null.</summary>
    private async Task<T> InAsync<T>(
        string email, int? tenantId, bool isTenantAdmin, Func<IApplicationDbContext, TestUser, Task<T>> action)
    {
        var userId = await TestProjects.UserIdAsync(database, email, tenantId);
        await using var scope = tenantId is { } id ? database.CreateScope(id) : database.CreateScope();
        var user = new TestUser(userId, tenantId ?? Tenant.IthinkaId, isTenantAdmin: isTenantAdmin);
        return await action(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), user);
    }

    private Task<T> WorkItemsAsync<T>(string email, int? tenantId, Func<IWorkItemService, Task<T>> action) =>
        InAsync(email, tenantId, false, (db, user) =>
            action(new WorkItemService(db, user, new RecordingNotificationService(), TimeProvider.System)));

    private Task<T> MilestonesAsync<T>(string email, int? tenantId, Func<IMilestoneService, Task<T>> action) =>
        InAsync(email, tenantId, false, (db, user) => action(new MilestoneService(db, user)));

    private Task<T> LabelsAsync<T>(string email, int? tenantId, Func<ILabelService, Task<T>> action) =>
        InAsync(email, tenantId, true, (db, user) => action(new LabelService(db, user)));

    private Task<T> TemplatesAsync<T>(string email, int? tenantId, Func<IProjectTemplateService, Task<T>> action) =>
        InAsync(email, tenantId, true, (db, user) => action(new ProjectTemplateService(db, user)));

    private Task<T> AttachmentsAsync<T>(string email, int? tenantId, Func<IAttachmentService, Task<T>> action) =>
        InAsync(email, tenantId, false, (db, user) =>
            action(new AttachmentService(db, new LocalFileStorage(_root), user, TimeProvider.System)));

    private Task<T> DenemeAsync<T>(Func<IWorkItemService, Task<T>> action, string email = TestTenants.DenemeAnalyst) =>
        WorkItemsAsync(email, database.DenemeId, action);

    private Task<WorkItemDto> IthinkaItemAsync(int projectId, int itemId) =>
        WorkItemsAsync(TestProjects.Analyst, null, s => s.GetAsync(projectId, itemId, CancellationToken.None));

    private static Func<T, Task<bool>> Done<T>(Func<T, Task> action) => async s =>
    {
        await action(s);
        return true;
    };

    private static string UniqueName(string prefix) => $"{prefix} {Guid.NewGuid():N}"[..30];

    /// <summary>An Ithinka project with one work item in one milestone, and a Deneme project with one work item.</summary>
    private async Task<(int IthinkaProject, int IthinkaItem, int IthinkaMilestone, int DenemeProject, int DenemeItem)> ArrangeAsync()
    {
        var ithinkaProject = await TestProjects.CreateAsync(database);
        var ithinkaMilestone = await TestWorkItems.CreateMilestoneAsync(database, ithinkaProject, "Analiz");
        var ithinkaItem = await TestWorkItems.CreateAsync(database, ithinkaProject, "Ithinka görevi", milestoneId: ithinkaMilestone);
        var denemeProject = await TestProjects.CreateAsync(database, tenantId: database.DenemeId);
        var denemeItem = await TestWorkItems.CreateAsync(database, denemeProject, "Deneme görevi", tenantId: database.DenemeId);
        return (ithinkaProject, ithinkaItem, ithinkaMilestone, denemeProject, denemeItem);
    }

    // ---- Work items ----

    [Fact]
    public async Task OtherCompany_CannotListOrReadTheProjectsWorkItemsAndMilestones()
    {
        var (project, item, _, _, _) = await ArrangeAsync();

        await Assert.ThrowsAsync<NotFoundException>(() => DenemeAsync(
            s => s.ListAsync(project, new WorkItemFilter(), FirstPage, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => DenemeAsync(s => s.GetAsync(project, item, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => MilestonesAsync(TestTenants.DenemeAnalyst, database.DenemeId,
            s => s.ListAsync(project, CancellationToken.None)));
    }

    [Fact]
    public async Task OtherCompany_CannotChangeTheWorkItemInAnyWay()
    {
        var (project, item, milestone, _, _) = await ArrangeAsync();
        var form = new SaveWorkItemDto { Title = "Başka şirket değiştirdi", Status = WorkItemStatus.Todo };

        await Assert.ThrowsAsync<NotFoundException>(() => DenemeAsync(
            s => s.UpdateAsync(project, item, form, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => DenemeAsync(
            s => s.BulkUpdateAsync(project, new BulkWorkItemsDto { WorkItemIds = [item], Status = WorkItemStatus.Canceled }, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => DenemeAsync(
            s => s.CreateAsync(project, new SaveWorkItemDto { Title = "Sızma" }, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => DenemeAsync(Done<IWorkItemService>(
            s => s.ReorderAsync(project, new WorkItemOrderDto { MilestoneId = milestone, WorkItemIds = [item] }, CancellationToken.None))));
        await Assert.ThrowsAsync<NotFoundException>(() => MilestonesAsync(TestTenants.DenemeProjectManager, database.DenemeId,
            Done<IMilestoneService>(s => s.DeactivateAsync(project, milestone, CancellationToken.None))));

        var saved = await IthinkaItemAsync(project, item);
        Assert.Equal(("Ithinka görevi", WorkItemStatus.Backlog, milestone), (saved.Title, saved.Status, saved.MilestoneId!.Value));
    }

    [Fact]
    public async Task OtherCompany_CannotReachTheWorkItemThroughItsOwnProject()
    {
        var (ithinkaProject, ithinkaItem, ithinkaMilestone, denemeProject, denemeItem) = await ArrangeAsync();

        // Ithinka's item id in Deneme's own project is an unknown item.
        await Assert.ThrowsAsync<NotFoundException>(() => DenemeAsync(s => s.GetAsync(denemeProject, ithinkaItem, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => DenemeAsync(
            s => s.BulkUpdateAsync(denemeProject, new BulkWorkItemsDto { WorkItemIds = [denemeItem, ithinkaItem], Status = WorkItemStatus.Todo }, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => DenemeAsync(Done<IWorkItemService>(
            s => s.ReorderAsync(denemeProject, new WorkItemOrderDto { WorkItemIds = [denemeItem, ithinkaItem] }, CancellationToken.None))));

        // Ithinka's milestone cannot hold Deneme's new item.
        var error = await Assert.ThrowsAsync<FieldValidationException>(() => DenemeAsync(
            s => s.CreateAsync(denemeProject, new SaveWorkItemDto { Title = "Yeni", MilestoneId = ithinkaMilestone }, CancellationToken.None)));
        Assert.True(error.Errors.ContainsKey("milestoneId"));

        Assert.Equal(WorkItemStatus.Backlog, (await IthinkaItemAsync(ithinkaProject, ithinkaItem)).Status);
        Assert.Equal(1, (await DenemeAsync(s => s.ListAsync(denemeProject, new WorkItemFilter(), FirstPage, CancellationToken.None))).TotalCount);
    }

    [Fact]
    public async Task WaitingLink_CannotJoinTwoCompaniesItems()
    {
        var (_, ithinkaItem, _, denemeProject, denemeItem) = await ArrangeAsync();

        await Assert.ThrowsAsync<NotFoundException>(() => WorkItemsAsync(TestTenants.DenemeProjectManager, database.DenemeId,
            Done<IWorkItemService>(s => s.AddWaitsForAsync(denemeProject, denemeItem, new AddWaitsForDto { WaitsForId = ithinkaItem }, CancellationToken.None))));

        var item = await DenemeAsync(s => s.GetAsync(denemeProject, denemeItem, CancellationToken.None));
        Assert.Empty(item.WaitsFor);
        Assert.False(item.IsBlocked);
    }

    [Fact]
    public async Task OtherCompanysUserAndLabel_CannotBeGivenToAWorkItem()
    {
        var (_, _, _, denemeProject, denemeItem) = await ArrangeAsync();
        var ithinkaUser = await TestProjects.UserIdAsync(database, TestProjects.Developer);
        var ithinkaLabel = await TestWorkItems.CreateLabelAsync(database);

        var create = await Assert.ThrowsAsync<FieldValidationException>(() => DenemeAsync(s => s.CreateAsync(denemeProject,
            new SaveWorkItemDto { Title = "Yeni", AssigneeIds = [ithinkaUser], LabelIds = [ithinkaLabel] }, CancellationToken.None)));
        var bulkUser = await Assert.ThrowsAsync<FieldValidationException>(() => DenemeAsync(s => s.BulkUpdateAsync(denemeProject,
            new BulkWorkItemsDto { WorkItemIds = [denemeItem], AddAssigneeIds = [ithinkaUser] }, CancellationToken.None)));
        var bulkLabel = await Assert.ThrowsAsync<FieldValidationException>(() => DenemeAsync(s => s.BulkUpdateAsync(denemeProject,
            new BulkWorkItemsDto { WorkItemIds = [denemeItem], AddLabelIds = [ithinkaLabel] }, CancellationToken.None)));

        Assert.True(create.Errors.ContainsKey("assigneeIds") || create.Errors.ContainsKey("labelIds"));
        Assert.True(bulkUser.Errors.ContainsKey("addAssigneeIds"));
        Assert.True(bulkLabel.Errors.ContainsKey("addLabelIds"));
        var item = await DenemeAsync(s => s.GetAsync(denemeProject, denemeItem, CancellationToken.None));
        Assert.Empty(item.Assignees);
        Assert.Empty(item.Labels);
    }

    [Fact]
    public async Task Search_FindsOnlyTheCompanysOwnWorkItems()
    {
        var word = $"Izolasyon{Guid.NewGuid():N}"[..20];
        var ithinkaProject = await TestProjects.CreateAsync(database);
        await TestWorkItems.CreateAsync(database, ithinkaProject, $"{word} Ithinka");
        var denemeProject = await TestProjects.CreateAsync(database, tenantId: database.DenemeId);
        await TestWorkItems.CreateAsync(database, denemeProject, $"{word} Deneme", tenantId: database.DenemeId);

        var found = await InAsync(TestTenants.DenemeAnalyst, database.DenemeId, false,
            (db, _) => new SearchService(db).SearchAsync(word, CancellationToken.None));

        var row = Assert.Single(found.WorkItems.Items);
        Assert.Equal((denemeProject, $"{word} Deneme"), (row.ProjectId, row.Title));
    }

    // ---- Labels ----

    [Fact]
    public async Task Labels_AreListedAndChangedOnlyByTheirCompany()
    {
        var ithinkaLabel = await TestWorkItems.CreateLabelAsync(database);
        var denemeLabel = await TestWorkItems.CreateLabelAsync(database, tenantId: database.DenemeId);

        var denemeList = await LabelsAsync(TestTenants.DenemeManager, database.DenemeId,
            s => s.ListAsync(activeOnly: false, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => LabelsAsync(TestTenants.DenemeManager, database.DenemeId,
            s => s.UpdateAsync(ithinkaLabel, new UpdateLabelDto { Name = "Değişti", Color = "#000000", IsActive = false }, CancellationToken.None)));

        Assert.Contains(denemeList, l => l.Id == denemeLabel);
        Assert.DoesNotContain(denemeList, l => l.Id == ithinkaLabel);
        var ithinkaList = await LabelsAsync(TestProjects.Manager, null, s => s.ListAsync(activeOnly: false, CancellationToken.None));
        Assert.True(ithinkaList.Single(l => l.Id == ithinkaLabel).IsActive);
    }

    [Fact]
    public async Task LabelName_MayBeUsedByEachCompany()
    {
        var name = UniqueName("Etiket");

        var ithinka = await LabelsAsync(TestProjects.Manager, null,
            s => s.CreateAsync(new CreateLabelDto { Name = name, Color = "#336699" }, CancellationToken.None));
        var deneme = await LabelsAsync(TestTenants.DenemeManager, database.DenemeId,
            s => s.CreateAsync(new CreateLabelDto { Name = name, Color = "#336699" }, CancellationToken.None));

        Assert.NotEqual(ithinka.Id, deneme.Id);
    }

    // ---- Project templates ----

    private static SaveProjectTemplateDto Template(string name, params int[] labelIds) => new()
    {
        Name = name,
        Content = new ProjectTemplateContentDto
        {
            Milestones = [new TemplateMilestoneDto { Key = "m1", Name = "Analiz" }],
            WorkItems = [new TemplateWorkItemDto { Key = "w1", MilestoneKey = "m1", Title = "Talep alınır", LabelIds = [.. labelIds] }],
        },
    };

    [Fact]
    public async Task Templates_AreListedAndReadOnlyByTheirCompany_AndTheNameMayRepeat()
    {
        var name = UniqueName("Şablon");
        var ithinka = await TemplatesAsync(TestProjects.Manager, null, s => s.CreateAsync(Template(name), CancellationToken.None));
        var deneme = await TemplatesAsync(TestTenants.DenemeManager, database.DenemeId, s => s.CreateAsync(Template(name), CancellationToken.None));

        var denemeList = await TemplatesAsync(TestTenants.DenemeManager, database.DenemeId, s => s.ListAsync(activeOnly: false, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => TemplatesAsync(TestTenants.DenemeManager, database.DenemeId,
            s => s.GetAsync(ithinka.Id, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => TemplatesAsync(TestTenants.DenemeManager, database.DenemeId,
            s => s.UpdateAsync(ithinka.Id, Template(name) with { IsActive = false }, CancellationToken.None)));

        Assert.Contains(denemeList, t => t.Id == deneme.Id);
        Assert.DoesNotContain(denemeList, t => t.Id == ithinka.Id);
        Assert.True((await TemplatesAsync(TestProjects.Manager, null, s => s.GetAsync(ithinka.Id, CancellationToken.None))).IsActive);
    }

    [Fact]
    public async Task Template_CannotUseTheOtherCompanysLabel()
    {
        var ithinkaLabel = await TestWorkItems.CreateLabelAsync(database);

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => TemplatesAsync(TestTenants.DenemeManager, database.DenemeId,
            s => s.CreateAsync(Template(UniqueName("Şablon"), ithinkaLabel), CancellationToken.None)));

        Assert.Contains(error.Errors.Keys, key => key.EndsWith("labelIds", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Template_OfTheOtherCompany_CannotOpenAProject_AndNoProjectIsSaved()
    {
        var ithinka = await TemplatesAsync(TestProjects.Manager, null, s => s.CreateAsync(Template(UniqueName("Şablon")), CancellationToken.None));
        var name = UniqueName("Sızan proje");

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => InAsync(TestTenants.DenemeAnalyst, database.DenemeId, false,
            (db, user) => new ProjectService(db, user, new RecordingNotificationService()).CreateAsync(
                CreateProjectDtoTests.Valid() with { Name = name, AssigneeIds = [user.UserId!.Value], TemplateId = ithinka.Id },
                CancellationToken.None)));

        Assert.True(error.Errors.ContainsKey("templateId"));
        Assert.False(await InAsync(TestTenants.DenemeAnalyst, database.DenemeId, false,
            (db, _) => db.Projects.AnyAsync(p => p.Name == name)));
    }

    [Fact]
    public async Task TemplateFromProject_OfTheOtherCompany_IsNotFound()
    {
        var (ithinkaProject, _, _, _, _) = await ArrangeAsync();

        await Assert.ThrowsAsync<NotFoundException>(() => TemplatesAsync(TestTenants.DenemeManager, database.DenemeId,
            s => s.CreateFromProjectAsync(ithinkaProject, new TemplateFromProjectDto { Name = UniqueName("Kopya") }, CancellationToken.None)));
    }

    // ---- Attachments ----

    private static AttachmentUpload Pdf(string fileName)
    {
        var bytes = Encoding.UTF8.GetBytes("gizli içerik");
        return new AttachmentUpload(fileName, "application/pdf", bytes.Length, new MemoryStream(bytes));
    }

    [Fact]
    public async Task Attachment_CannotBeDownloadedOrRemovedByTheOtherCompany()
    {
        var (project, item, _, denemeProject, denemeItem) = await ArrangeAsync();
        var attachment = await AttachmentsAsync(TestProjects.Analyst, null,
            s => s.UploadAsync(project, item, Pdf("sozlesme.pdf"), CancellationToken.None));

        await Assert.ThrowsAsync<NotFoundException>(() => AttachmentsAsync(TestTenants.DenemeAnalyst, database.DenemeId,
            s => s.OpenAsync(project, item, attachment.Id, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => AttachmentsAsync(TestTenants.DenemeAnalyst, database.DenemeId,
            Done<IAttachmentService>(s => s.RemoveAsync(project, item, attachment.Id, CancellationToken.None))));
        // Nor through Deneme's own project and item.
        await Assert.ThrowsAsync<NotFoundException>(() => AttachmentsAsync(TestTenants.DenemeAnalyst, database.DenemeId,
            s => s.OpenAsync(denemeProject, denemeItem, attachment.Id, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(() => AttachmentsAsync(TestTenants.DenemeAnalyst, database.DenemeId,
            s => s.UploadAsync(project, item, Pdf("sizma.pdf"), CancellationToken.None)));

        var saved = await IthinkaItemAsync(project, item);
        Assert.Equal(["sozlesme.pdf"], saved.Attachments.Select(a => a.FileName));
        var file = await AttachmentsAsync(TestProjects.Analyst, null, s => s.OpenAsync(project, item, attachment.Id, CancellationToken.None));
        await using (file.Content)
        {
            Assert.Equal("sozlesme.pdf", file.FileName);
        }
    }
}
