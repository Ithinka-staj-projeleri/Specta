using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Projects;
using Isdlc.Application.Projects.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Identity;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Projects;

/// <summary>
/// Requests and projects on a real database. Expectations: docs/projects-api.md.
/// Every test opens requests as a Business Analyst of its own and assigns them to that analyst, so the requests do
/// not show up in other tests' "my work" lists and seed projects are never changed.
/// Proje No is shared by every test, so number tests check "one more than the highest", never a fixed number.
/// Cross test (PLANNING.md): Baran → Dide's modules.
/// </summary>
[Collection("Database")]
public class ProjectServiceTests(DatabaseFixture database)
{
    private static readonly PageRequest FirstPage = new() { Page = 1, PageSize = 100 };

    /// <summary>The service as one user would call it, with notifications kept for checking.</summary>
    private async Task<(T Result, RecordingNotificationService Notifications)> AsAsync<T>(
        int? userId, Func<IProjectService, Task<T>> action)
    {
        await using var scope = database.CreateScope();
        var notifications = new RecordingNotificationService();
        var service = new ProjectService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(userId),
            notifications);
        return (await action(service), notifications);
    }

    private async Task<ProjectDto> CreateAsync(int userId, CreateProjectDto request) =>
        (await AsAsync(userId, s => s.CreateAsync(request, CancellationToken.None))).Result;

    private async Task<PagedResult<ProjectListItemDto>> ListAsync(ProjectFilter filter) =>
        (await AsAsync(null, s => s.ListAsync(filter, FirstPage, CancellationToken.None))).Result;

    /// <summary>A user of this test only, so seed users are never changed.</summary>
    private async Task<int> NewUserAsync(Permission? permission, bool isActive = true, string? fullName = null)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var user = new User
        {
            FullName = fullName ?? $"Test {permission?.ToString() ?? "Üye"}",
            Email = $"projects-{Guid.NewGuid():N}@isdlc.local",
            Permissions = permission is { } given ? [new UserPermission { Permission = given }] : [],
            IsActive = isActive,
            CreatedAt = DateTime.UtcNow,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>A valid request whose owner is the given user; every test changes only what it checks.</summary>
    private static CreateProjectDto Request(int analystId, string? name = null) =>
        CreateProjectDtoTests.Valid() with { Name = name ?? "Bayi Sipariş Portalı", OwnerId = analystId };

    /// <summary>A project written straight to the database, for list and code tests that need a given state.</summary>
    private async Task<int> InsertProjectAsync(
        int analystId, ProjectStatus status = ProjectStatus.Active, string? code = null,
        string name = "Liste testi", RequestSource source = RequestSource.Internal, ProjectKind kind = ProjectKind.Request)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var project = new Project
        {
            Code = code ?? $"T-{Guid.NewGuid():N}"[..14],
            Name = name,
            Description = "Test için oluşturuldu.",
            Kind = kind,
            Source = source,
            RequestChannel = RequestChannel.Email,
            RequestType = RequestType.NewProject,
            CustomerName = "Test",
            RequesterName = "Test",
            OwnerId = analystId,
            Status = status,
            RequestDate = new DateOnly(2026, 11, 1),
        };
        db.Projects.Add(project);
        await db.SaveChangesAsync();
        return project.Id;
    }

    // ---- Create ----

    [Fact]
    public async Task Create_AsAnalyst_StartsUnderReviewWithoutPriorityOrLevel()
    {
        var analyst = await NewUserAsync(Permission.Analysis, fullName: "Test Analist");

        var project = await CreateAsync(analyst, Request(analyst));

        // Faz 8, karar 17a: a new request is Değerlendirmede; there is no flow step any more.
        Assert.Equal((ProjectStatus.UnderReview, ProjectStatusCategory.Waiting), (project.Status, project.StatusCategory));
        Assert.Equal(ProjectKind.Request, project.Kind);
        Assert.Null(project.Priority);
        Assert.Null(project.Level);
        Assert.Matches("^[1-9][0-9]*$", project.Code);
        // CreatedBy is not checked here: AuditableEntityInterceptor takes the user from the fixture's DI container
        // (Elif Yılmaz), not from the TestUser given to the service. In the API both are the signed-in user.
        Assert.Equal(new UserSummaryDto(analyst, "Test Analist"), project.Owner);
    }

    [Fact]
    public async Task Create_TextWithSpaces_IsSavedTrimmed()
    {
        var analyst = await NewUserAsync(Permission.Analysis);

        var project = await CreateAsync(analyst, Request(analyst) with
        {
            Name = "  Bayi Portalı  ",
            Description = "  Açıklama  ",
            CustomerName = "  Ege Gıda  ",
            RequesterName = "  Satış Direktörü  ",
            RequesterContact = "  0232 000 00 00  ",
            Notes = "  Not  ",
        });

        Assert.Equal("Bayi Portalı", project.Name);
        Assert.Equal("Açıklama", project.Description);
        Assert.Equal("Ege Gıda", project.CustomerName);
        Assert.Equal("Satış Direktörü", project.RequesterName);
        Assert.Equal("0232 000 00 00", project.RequesterContact);
        Assert.Equal("Not", project.Notes);
    }

    [Fact]
    public async Task Create_OptionalTextOnlySpaces_IsSavedAsEmpty()
    {
        var analyst = await NewUserAsync(Permission.Analysis);

        var project = await CreateAsync(analyst, Request(analyst) with { RequesterContact = "   ", Notes = " " });

        Assert.Null(project.RequesterContact);
        Assert.Null(project.Notes);
    }

    [Fact]
    public async Task Create_OtherChannel_KeepsItsTextTrimmed()
    {
        var analyst = await NewUserAsync(Permission.Analysis);

        var project = await CreateAsync(analyst, Request(analyst) with
        {
            RequestChannel = RequestChannel.Other,
            RequestChannelOther = "  Fuar standı  ",
        });

        Assert.Equal(RequestChannel.Other, project.RequestChannel);
        Assert.Equal("Fuar standı", project.RequestChannelOther);
    }

    [Fact]
    public async Task Update_ChannelNoLongerOther_DropsTheOtherText()
    {
        // The text belongs to "Diğer" only; it is not kept behind another channel.
        var analyst = await NewUserAsync(Permission.Analysis);
        var created = await CreateAsync(analyst, Request(analyst) with
        {
            RequestChannel = RequestChannel.Other,
            RequestChannelOther = "Fuar standı",
        });

        var updated = (await AsAsync(analyst, s => s.UpdateAsync(created.Id, UpdateOf(Request(analyst)) with
        {
            RequestChannel = RequestChannel.Meeting,
            RequestChannelOther = "Fuar standı",
        }, CancellationToken.None))).Result;

        Assert.Equal(RequestChannel.Meeting, updated.RequestChannel);
        Assert.Null(updated.RequestChannelOther);
    }

    [Fact]
    public async Task Create_SavesTheRequestFormFields()
    {
        var analyst = await NewUserAsync(Permission.Analysis);

        var project = await CreateAsync(analyst, Request(analyst) with
        {
            Source = RequestSource.Affiliated,
            RequestChannel = RequestChannel.Phone,
            RequesterContact = "bilgi@ornek.com",
            Notes = "Toplantıda iletildi.",
            RequestDate = new DateOnly(2026, 11, 3),
        });

        Assert.Equal(RequestSource.Affiliated, project.Source);
        Assert.Equal(RequestChannel.Phone, project.RequestChannel);
        Assert.Equal("bilgi@ornek.com", project.RequesterContact);
        Assert.Equal("Toplantıda iletildi.", project.Notes);
        Assert.Equal(new DateOnly(2026, 11, 3), project.RequestDate);
    }

    [Fact]
    public async Task Create_ReturnsWhatGetReturns()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var owner = await NewUserAsync(null);

        var created = await CreateAsync(analyst, Request(analyst) with { OwnerId = owner });
        var read = (await AsAsync(null, s => s.GetAsync(created.Id, CancellationToken.None))).Result;

        // CustomValues is a dictionary, which records compare by reference: compared by content on its own.
        Assert.Equal(created with { CustomValues = read.CustomValues }, read);
        Assert.Equal(created.CustomValues.Keys, read.CustomValues.Keys);
        Assert.Equal(owner, read.Owner?.Id);
    }

    [Fact]
    public async Task Create_ProjectNo_IsOneMoreThanTheHighest()
    {
        var analyst = await NewUserAsync(Permission.Analysis);

        var first = await CreateAsync(analyst, Request(analyst));
        var second = await CreateAsync(analyst, Request(analyst));

        Assert.Equal(long.Parse(first.Code) + 1, long.Parse(second.Code));
    }

    [Fact]
    public async Task Create_AfterANumberWithMoreDigits_GetsItsSuccessorNotA999Successor()
    {
        // Ordering by text alone would take "999…" as the highest number and give the taken "1000…" again.
        var analyst = await NewUserAsync(Permission.Analysis);
        var digits = (await CreateAsync(analyst, Request(analyst))).Code.Length + 1;
        var nines = new string('9', digits);            // e.g. "999"
        var power = "1" + new string('0', digits);      // e.g. "1000"
        await InsertProjectAsync(analyst, code: nines);
        await InsertProjectAsync(analyst, code: power);

        var project = await CreateAsync(analyst, Request(analyst));

        Assert.Equal(long.Parse(power) + 1, long.Parse(project.Code));
    }

    [Fact]
    public async Task Create_RecordsWithOtherCodes_DoNotChangeTheNumbering()
    {
        // Test records written straight to the database have codes like "T-…"; they are not Proje No values.
        var analyst = await NewUserAsync(Permission.Analysis);
        var before = await CreateAsync(analyst, Request(analyst));
        await InsertProjectAsync(analyst, code: $"ZZ-{Guid.NewGuid():N}"[..19]);

        var after = await CreateAsync(analyst, Request(analyst));

        Assert.Equal(long.Parse(before.Code) + 1, long.Parse(after.Code));
    }

    [Theory]
    [InlineData(Permission.Approval)]
    [InlineData(Permission.ProjectManagement)]
    [InlineData(null)]
    public async Task Create_WithoutAnalysisPermission_Throws403NamingTheAdministrators(Permission? permission)
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var someone = await NewUserAsync(permission);

        var error = await Assert.ThrowsAsync<ForbiddenException>(() => CreateAsync(someone, Request(analyst)));

        // Ithinka's company administrator is Mert Kaya (Seed/users.json); other tests may add more, so the start is checked.
        Assert.StartsWith(
            "Talep açmak için «Analiz» yetkisi gerekir. Şirket yöneticinizden isteyin: ", error.Message);
        Assert.Contains("Mert Kaya", error.Message);
    }

    [Fact]
    public async Task Create_ByAnInactiveUser_Throws403()
    {
        var inactive = await NewUserAsync(Permission.Analysis, isActive: false);

        await Assert.ThrowsAsync<ForbiddenException>(() => CreateAsync(inactive, Request(inactive)));
    }

    [Fact]
    public async Task Create_NotSignedIn_Throws403()
    {
        var analyst = await NewUserAsync(Permission.Analysis);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => AsAsync(null, s => s.CreateAsync(Request(analyst), CancellationToken.None)));
    }

    [Fact]
    public async Task Create_OwnerWithoutPermissions_IsAllowed()
    {
        // The owner (Sorumlu) is any active user of the company; no permission is needed to answer for a project.
        var analyst = await NewUserAsync(Permission.Analysis);
        var developer = await NewUserAsync(null);

        var project = await CreateAsync(analyst, Request(analyst) with { OwnerId = developer });

        Assert.Equal(developer, project.Owner?.Id);
    }

    [Fact]
    public async Task Create_InactiveOwner_Throws400()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var inactive = await NewUserAsync(Permission.Analysis, isActive: false);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(
            () => CreateAsync(analyst, Request(analyst) with { OwnerId = inactive }));

        Assert.Equal("Seçilen kişi aktif bir kullanıcı değil.", error.Message);
    }

    [Fact]
    public async Task Create_OwnerFromAnotherCompany_Throws400()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var outsider = await TestProjects.UserIdAsync(database, TestTenants.DenemeAnalyst, database.DenemeId);

        await Assert.ThrowsAsync<BusinessRuleException>(
            () => CreateAsync(analyst, Request(analyst) with { OwnerId = outsider }));
    }

    [Fact]
    public async Task Create_WithoutOwner_IsAllowed()
    {
        var analyst = await NewUserAsync(Permission.Analysis);

        var project = await CreateAsync(analyst, Request(analyst) with { OwnerId = null });

        Assert.Null(project.Owner);
    }

    [Fact]
    public async Task Create_RejectedRequest_SavesNothing()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var inactive = await NewUserAsync(null, isActive: false);
        var uniqueName = $"Kaydedilmemeli {Guid.NewGuid():N}";

        await Assert.ThrowsAsync<BusinessRuleException>(
            () => CreateAsync(analyst, Request(analyst, uniqueName) with { OwnerId = inactive }));

        Assert.Equal(0, (await ListAsync(new ProjectFilter { Search = uniqueName })).TotalCount);
    }

    [Fact]
    public async Task Create_AnotherOwner_IsNotified()
    {
        var opener = await NewUserAsync(Permission.Analysis);
        var owner = await NewUserAsync(null);

        var (project, notifications) = await AsAsync(opener, s => s.CreateAsync(
            Request(owner, "Bayi Portalı"), CancellationToken.None));

        var sent = Assert.Single(notifications.Sent);
        Assert.Equal([owner], sent.UserIds);
        Assert.Equal(project.Id, sent.ProjectId);
        Assert.Equal($"{project.Code} · Bayi Portalı projesinin sorumlusu oldunuz.", sent.Message);
    }

    [Fact]
    public async Task Create_AssignsThemselves_NotifiesNobody()
    {
        var analyst = await NewUserAsync(Permission.Analysis);

        var (_, notifications) = await AsAsync(analyst, s => s.CreateAsync(Request(analyst), CancellationToken.None));

        Assert.Empty(notifications.Sent);
    }

    // ---- Get ----

    [Fact]
    public async Task Get_MissingProject_Throws404()
    {
        var error = await Assert.ThrowsAsync<NotFoundException>(
            () => AsAsync(null, s => s.GetAsync(int.MaxValue, CancellationToken.None)));

        Assert.Equal("Proje bulunamadı.", error.Message);
    }

    [Fact]
    public async Task Get_LostProject_ShowsItsStatusAndCategory()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var projectId = await InsertProjectAsync(analyst, ProjectStatus.Lost);

        var project = (await AsAsync(null, s => s.GetAsync(projectId, CancellationToken.None))).Result;

        Assert.Equal((ProjectStatus.Lost, ProjectStatusCategory.Canceled), (project.Status, project.StatusCategory));
    }

    // ---- Add-ons (ek geliştirme, D3) ----

    /// <summary>A project an add-on can be opened on by default: an accepted request (Devam Ediyor).</summary>
    private async Task<(int Id, string Code)> AcceptedProjectAsync(int analystId, ProjectStatus status = ProjectStatus.Active)
    {
        // Short codes: an add-on adds " / EG-01" and codes are at most 20 characters.
        var code = $"A{Guid.NewGuid():N}"[..8];
        return (await InsertProjectAsync(analystId, status, code), code);
    }

    private static CreateProjectDto AddOnRequest(int analystId, int parentId) =>
        Request(analystId, "Butona yeni alan") with { RequestType = RequestType.AdditionalModule, ParentProjectId = parentId };

    [Fact]
    public async Task Create_AddOn_IsARequestUnderItsProjectsNumber()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst);

        var addOn = await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));

        Assert.Equal($"{parent.Code} / EG-01", addOn.Code);
        Assert.Equal(new ParentProjectDto(parent.Id, parent.Code, "Liste testi"), addOn.ParentProject);
        Assert.Equal(RequestType.AdditionalModule, addOn.RequestType);
        Assert.Equal((ProjectKind.Request, ProjectStatus.UnderReview), (addOn.Kind, addOn.Status));
    }

    [Fact]
    public async Task Create_SecondAddOn_GetsTheNextNumberOfThatProject()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst);
        var other = await AcceptedProjectAsync(analyst);
        await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));
        await CreateAsync(analyst, AddOnRequest(analyst, other.Id));

        var second = await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));

        Assert.Equal($"{parent.Code} / EG-02", second.Code);
    }

    [Fact]
    public async Task Create_AddOn_DoesNotTakeAProjectNo()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst);
        var before = await CreateAsync(analyst, Request(analyst));
        await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));

        var after = await CreateAsync(analyst, Request(analyst));

        Assert.Equal(long.Parse(before.Code) + 1, long.Parse(after.Code));
    }

    [Fact]
    public async Task Create_AddOnOfAClosedProject_IsAllowed()
    {
        // A delivered project still gets add-ons.
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst, ProjectStatus.Closed);

        var addOn = await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));

        Assert.Equal(parent.Id, addOn.ParentProject?.Id);
    }

    [Theory]
    [InlineData(ProjectStatus.UnderReview)] // still a request
    [InlineData(ProjectStatus.Postponed)]
    [InlineData(ProjectStatus.Rejected)]
    [InlineData(ProjectStatus.Lost)]
    [InlineData(ProjectStatus.Redirected)]
    public async Task Create_AddOnOfAProjectNotAcceptedOrClosed_Throws400(ProjectStatus status)
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst, status);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(
            () => CreateAsync(analyst, AddOnRequest(analyst, parent.Id)));

        Assert.Equal("Ek geliştirme yalnızca kabul edilmiş (Planlandı, Devam Ediyor) ya da tamamlanmış bir projeye açılabilir.", error.Message);
    }

    [Fact]
    public async Task Create_AddOnOfAnAddOn_Throws400()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst);
        var addOn = await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(
            () => CreateAsync(analyst, AddOnRequest(analyst, addOn.Id)));

        Assert.Equal("Ek geliştirme yalnızca bir yeni yazılım projesine açılabilir.", error.Message);
    }

    [Fact]
    public async Task Create_AddOnOfAMissingProject_Throws400()
    {
        var analyst = await NewUserAsync(Permission.Analysis);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(
            () => CreateAsync(analyst, AddOnRequest(analyst, int.MaxValue)));

        Assert.Equal("Ek geliştirmenin ait olduğu proje bulunamadı.", error.Message);
    }

    [Fact]
    public async Task Update_AddOnOfAnotherProject_Throws400()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst);
        var other = await AcceptedProjectAsync(analyst);
        var addOn = await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => AsAsync(analyst, s => s.UpdateAsync(
            addOn.Id, UpdateOf(AddOnRequest(analyst, other.Id)), CancellationToken.None)));

        Assert.Equal("Ek geliştirmenin ait olduğu proje değiştirilemez.", error.Message);
    }

    [Fact]
    public async Task Update_NewProjectIntoAnAddOn_Throws400()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst);
        var created = await CreateAsync(analyst, Request(analyst));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => AsAsync(analyst, s => s.UpdateAsync(
            created.Id, UpdateOf(AddOnRequest(analyst, parent.Id)), CancellationToken.None)));

        Assert.Equal("Yeni yazılım projesi sonradan ek geliştirmeye çevrilemez.", error.Message);
    }

    [Fact]
    public async Task Update_AddOnWithItsOwnProject_ChangesTheInformation()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst);
        var addOn = await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));

        var updated = (await AsAsync(analyst, s => s.UpdateAsync(
            addOn.Id, UpdateOf(AddOnRequest(analyst, parent.Id)) with { Name = "İmza alanı" },
            CancellationToken.None))).Result;

        Assert.Equal("İmza alanı", updated.Name);
        Assert.Equal(addOn.Code, updated.Code);
    }

    [Fact]
    public async Task List_ParentProjectId_ListsOnlyThatProjectsAddOnsNewestFirst()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst);
        var other = await AcceptedProjectAsync(analyst);
        var first = await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));
        var second = await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));
        await CreateAsync(analyst, AddOnRequest(analyst, other.Id));

        var result = await ListAsync(new ProjectFilter { ParentProjectId = parent.Id });

        Assert.Equal([second.Id, first.Id], result.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task List_AcceptsAddOns_ListsOnlyAcceptedOrClosedNewProjects()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var accepted = await AcceptedProjectAsync(analyst);
        var planned = await AcceptedProjectAsync(analyst, ProjectStatus.Planned);
        var closed = await AcceptedProjectAsync(analyst, ProjectStatus.Closed);
        await AcceptedProjectAsync(analyst, ProjectStatus.UnderReview);        // still a request
        await AcceptedProjectAsync(analyst, ProjectStatus.Rejected);
        await CreateAsync(analyst, AddOnRequest(analyst, accepted.Id));         // an add-on itself

        var result = await ListAsync(new ProjectFilter { AcceptsAddOns = true, PersonId = analyst });

        Assert.Equal(new[] { accepted.Id, planned.Id, closed.Id }.Order(), result.Items.Select(p => p.Id).Order());
    }

    [Fact]
    public async Task List_SearchByProjectNo_AlsoFindsItsAddOns()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var parent = await AcceptedProjectAsync(analyst);
        var addOn = await CreateAsync(analyst, AddOnRequest(analyst, parent.Id));

        var result = await ListAsync(new ProjectFilter { Search = parent.Code });

        // The add-on is listed right before its project.
        Assert.Equal([addOn.Id, parent.Id], result.Items.Select(p => p.Id));
    }

    // ---- Update ----

    private static UpdateProjectDto UpdateOf(CreateProjectDto request) => new()
    {
        Name = request.Name,
        Description = request.Description,
        Source = request.Source,
        RequestChannel = request.RequestChannel,
        RequestChannelOther = request.RequestChannelOther,
        RequestType = request.RequestType,
        ParentProjectId = request.ParentProjectId,
        CustomerName = request.CustomerName,
        RequesterName = request.RequesterName,
        RequesterContact = request.RequesterContact,
        Notes = request.Notes,
        OwnerId = request.OwnerId,
        RequestDate = request.RequestDate,
        DueDate = request.DueDate,
    };

    [Fact]
    public async Task Update_AnyActiveUser_ChangesTheInformationButNotCodeOrStatus()
    {
        // Decision 1: editing is open to every active user, not only analysts.
        var analyst = await NewUserAsync(Permission.Analysis);
        var developer = await NewUserAsync(null);
        var created = await CreateAsync(analyst, Request(analyst));

        var update = UpdateOf(Request(analyst)) with
        {
            Name = "Yeni ad",
            CustomerName = "Yeni müşteri",
            RequestType = RequestType.AdditionalModule,
            DueDate = new DateOnly(2027, 6, 1),
        };
        var updated = (await AsAsync(developer, s => s.UpdateAsync(created.Id, update, CancellationToken.None))).Result;

        Assert.Equal("Yeni ad", updated.Name);
        Assert.Equal("Yeni müşteri", updated.CustomerName);
        Assert.Equal(RequestType.AdditionalModule, updated.RequestType);
        Assert.Equal(new DateOnly(2027, 6, 1), updated.DueDate);
        Assert.Equal(created.Code, updated.Code);
        Assert.Equal(created.Status, updated.Status);
        Assert.Equal(created.CreatedBy, updated.CreatedBy);
        Assert.NotNull(updated.UpdatedAt);
    }

    // ---- Statuses that take records (docs/work-items.md → 3.5) ----

    [Theory]
    [InlineData(ProjectStatus.Postponed)]
    [InlineData(ProjectStatus.Closed)]
    [InlineData(ProjectStatus.Rejected)]
    [InlineData(ProjectStatus.Lost)]
    [InlineData(ProjectStatus.Redirected)]
    public async Task Update_ProjectThatTakesNoRecords_Throws409(ProjectStatus status)
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var projectId = await InsertProjectAsync(analyst, status);

        var error = await Assert.ThrowsAsync<ConflictException>(() => AsAsync(analyst,
            s => s.UpdateAsync(projectId, UpdateOf(Request(analyst)), CancellationToken.None)));

        Assert.Equal(ProjectAccess.NotWritableMessage, error.Message);
    }

    [Theory]
    [InlineData(ProjectStatus.UnderReview)]
    [InlineData(ProjectStatus.Planned)]
    [InlineData(ProjectStatus.Active)]
    public async Task Update_ProjectThatTakesRecords_ChangesTheInformation(ProjectStatus status)
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var projectId = await InsertProjectAsync(analyst, status);

        var updated = (await AsAsync(analyst, s => s.UpdateAsync(
            projectId, UpdateOf(Request(analyst)) with { Name = "Yeni ad" }, CancellationToken.None))).Result;

        Assert.Equal(("Yeni ad", status), (updated.Name, updated.Status));
    }

    [Fact]
    public async Task Update_MissingProject_Throws404()
    {
        var analyst = await NewUserAsync(Permission.Analysis);

        await Assert.ThrowsAsync<NotFoundException>(() => AsAsync(analyst,
            s => s.UpdateAsync(int.MaxValue, UpdateOf(Request(analyst)), CancellationToken.None)));
    }

    [Fact]
    public async Task Update_NotSignedIn_Throws403()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var created = await CreateAsync(analyst, Request(analyst));

        await Assert.ThrowsAsync<ForbiddenException>(() => AsAsync(null,
            s => s.UpdateAsync(created.Id, UpdateOf(Request(analyst)), CancellationToken.None)));
    }

    [Fact]
    public async Task Update_InactiveOwner_Throws400AndChangesNothing()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var inactive = await NewUserAsync(null, isActive: false);
        var created = await CreateAsync(analyst, Request(analyst));

        await Assert.ThrowsAsync<BusinessRuleException>(() => AsAsync(analyst, s => s.UpdateAsync(
            created.Id, UpdateOf(Request(analyst)) with { Name = "Değişmemeli", OwnerId = inactive },
            CancellationToken.None)));

        var read = (await AsAsync(null, s => s.GetAsync(created.Id, CancellationToken.None))).Result;
        Assert.Equal(created.Name, read.Name);
    }

    [Fact]
    public async Task Update_NewOwner_IsNotified()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var owner = await NewUserAsync(null);
        var created = await CreateAsync(analyst, Request(analyst));

        var (_, notifications) = await AsAsync(analyst, s => s.UpdateAsync(
            created.Id, UpdateOf(Request(analyst)) with { OwnerId = owner }, CancellationToken.None));

        var sent = Assert.Single(notifications.Sent);
        Assert.Equal([owner], sent.UserIds);
    }

    [Fact]
    public async Task Update_SamePeople_NotifiesNobody()
    {
        var opener = await NewUserAsync(Permission.Analysis);
        var analyst = await NewUserAsync(Permission.Analysis);
        var created = await CreateAsync(opener, Request(analyst));

        var (_, notifications) = await AsAsync(opener, s => s.UpdateAsync(
            created.Id, UpdateOf(Request(analyst)) with { Name = "Yalnızca ad değişti" }, CancellationToken.None));

        Assert.Empty(notifications.Sent);
    }

    // ---- List ----

    [Fact]
    public async Task List_Tabs_TaleplerIsUnderReview_AktifIsPlannedAndActive()
    {
        // Karar 17: one list; the screen's tabs are status filters (docs/work-items.md → 4.7).
        var analyst = await NewUserAsync(Permission.Analysis);
        var request = await InsertProjectAsync(analyst, ProjectStatus.UnderReview);
        var planned = await InsertProjectAsync(analyst, ProjectStatus.Planned);
        var active = await InsertProjectAsync(analyst, ProjectStatus.Active);
        await InsertProjectAsync(analyst, ProjectStatus.Redirected);
        await InsertProjectAsync(analyst, ProjectStatus.Closed);

        var requests = await ListAsync(new ProjectFilter { PersonId = analyst, Status = [ProjectStatus.UnderReview] });
        var actives = await ListAsync(new ProjectFilter
        {
            PersonId = analyst, Status = [ProjectStatus.Planned, ProjectStatus.Active],
        });

        Assert.Equal([request], requests.Items.Select(p => p.Id));
        Assert.Equal(new[] { planned, active }.Order(), actives.Items.Select(p => p.Id).Order());
    }

    [Fact]
    public async Task List_Person_FindsProjectsTheyOwnHaveAWorkItemOrAnOpenIssueIn()
    {
        // "Tüm kişiler" filter: the projects the person works on, not only the ones they own.
        var owner = await NewUserAsync(Permission.Analysis);
        var person = await NewUserAsync(null);
        var owned = await InsertProjectAsync(person);
        var withItem = await InsertProjectAsync(owner);
        var withIssue = await InsertProjectAsync(owner);
        await InsertProjectAsync(owner);                                              // nothing of theirs
        await TestWorkItems.CreateAsync(database, withItem, assigneeIds: [person]);
        await AddOpenIssueAsync(withIssue, person);

        var result = await ListAsync(new ProjectFilter { PersonId = person });

        Assert.Equal(new[] { owned, withItem, withIssue }.Order(), result.Items.Select(p => p.Id).Order());
    }

    [Fact]
    public async Task List_Person_AnotherProjectsWorkItemOrIssueDoesNotCount()
    {
        var owner = await NewUserAsync(Permission.Analysis);
        var person = await NewUserAsync(null);
        var project = await InsertProjectAsync(owner);
        await TestWorkItems.CreateAsync(database, project);                           // nobody assigned
        await AddOpenIssueAsync(project, owner);

        Assert.Equal(0, (await ListAsync(new ProjectFilter { PersonId = person })).TotalCount);
    }

    private async Task AddOpenIssueAsync(int projectId, int ownerUserId)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        db.OpenIssues.Add(new OpenIssue
        {
            ProjectId = projectId,
            Code = $"AK-{Guid.NewGuid():N}"[..12],
            Type = OpenIssueType.Action,
            Title = "Kişi filtresi",
            OwnerUserId = ownerUserId,
        });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task List_NoStatus_ShowsEverything()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        await InsertProjectAsync(analyst, ProjectStatus.UnderReview);
        await InsertProjectAsync(analyst);
        await InsertProjectAsync(analyst, ProjectStatus.Rejected);

        Assert.Equal(3, (await ListAsync(new ProjectFilter { PersonId = analyst })).TotalCount);
    }

    [Fact]
    public async Task List_Status_KeepsOnlyThatStatus()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        await InsertProjectAsync(analyst);
        var lost = await InsertProjectAsync(analyst, ProjectStatus.Lost);

        var result = await ListAsync(new ProjectFilter { PersonId = analyst, Status = [ProjectStatus.Lost] });

        Assert.Equal([lost], result.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task List_ImprovementProposals_AreNotListed()
    {
        // They have their own menu (Süreç İyileştirme).
        var analyst = await NewUserAsync(Permission.Analysis);
        var request = await InsertProjectAsync(analyst);
        await InsertProjectAsync(analyst, kind: ProjectKind.Improvement);

        var result = await ListAsync(new ProjectFilter { PersonId = analyst });

        Assert.Equal([request], result.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task List_Search_FindsProjectNoNameOrCustomerIgnoringCase()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var token = Guid.NewGuid().ToString("N")[..10];
        var created = await CreateAsync(analyst, Request(analyst, $"Portal {token} Sipariş") with
        {
            CustomerName = $"Müşteri {token.ToUpperInvariant()}",
        });

        var byName = await ListAsync(new ProjectFilter { Search = $"portal {token}" });
        // Stored as "Müşteri ABC…", searched as "müşteri abc…".
        var byCustomer = await ListAsync(new ProjectFilter { Search = $"müşteri {token}" });
        var byCode = await ListAsync(new ProjectFilter { Search = created.Code });

        Assert.Equal([created.Id], byName.Items.Select(p => p.Id));
        Assert.Contains(byCustomer.Items, p => p.Id == created.Id);
        Assert.Contains(byCode.Items, p => p.Id == created.Id);
    }

    [Fact]
    public async Task List_SearchByProjectNo_MatchesTheWholeNumberOnly()
    {
        // "14" finds Proje No 14, not 114 or 140. (Names may still contain the digits; those match by name.)
        var analyst = await NewUserAsync(Permission.Analysis);
        var created = await CreateAsync(analyst, Request(analyst, "Numara araması"));
        var longer = await InsertProjectAsync(analyst, code: created.Code + "0", name: "Başka proje");

        var result = await ListAsync(new ProjectFilter { Search = created.Code, PersonId = analyst });

        Assert.Equal([created.Id], result.Items.Select(p => p.Id));
        Assert.DoesNotContain(result.Items, p => p.Id == longer);
    }

    [Fact]
    public async Task List_SearchWithSpaces_IsTrimmed()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var token = Guid.NewGuid().ToString("N")[..10];
        var created = await CreateAsync(analyst, Request(analyst, $"Ad {token}"));

        var result = await ListAsync(new ProjectFilter { Search = $"   {token}   " });

        Assert.Equal([created.Id], result.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task List_NewestRequestFirst_EvenAfterCode999()
    {
        // Not plain numbers, so the Proje No sequence of the other tests is not affected; the order rule is the same.
        var analyst = await NewUserAsync(Permission.Analysis);
        var prefix = $"L{Guid.NewGuid():N}"[..8];
        var code998 = await InsertProjectAsync(analyst, code: $"{prefix}998");
        var code1000 = await InsertProjectAsync(analyst, code: $"{prefix}1000");
        var code999 = await InsertProjectAsync(analyst, code: $"{prefix}999");

        var result = await ListAsync(new ProjectFilter { PersonId = analyst });

        Assert.Equal([code1000, code999, code998], result.Items.Select(p => p.Id));
    }

    [Fact]
    public async Task List_Paging_ReturnsThePageAndTheTotal()
    {
        var analyst = await NewUserAsync(Permission.Analysis);
        var prefix = $"P{Guid.NewGuid():N}"[..8];
        for (var i = 1; i <= 5; i++)
        {
            await InsertProjectAsync(analyst, code: $"{prefix}{i:D3}");
        }

        var page2 = (await AsAsync(null, s => s.ListAsync(
            new ProjectFilter { PersonId = analyst }, new PageRequest { Page = 2, PageSize = 2 },
            CancellationToken.None))).Result;

        Assert.Equal(5, page2.TotalCount);
        Assert.Equal([$"{prefix}003", $"{prefix}002"], page2.Items.Select(p => p.Code));
    }

    [Fact]
    public async Task List_Row_ShowsWorkItemProgressStatusCategoryAndOwner()
    {
        var analyst = await NewUserAsync(Permission.Analysis, fullName: "Liste Analisti");
        var projectId = await InsertProjectAsync(analyst);
        await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.Done);
        await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.Todo);
        await TestWorkItems.CreateAsync(database, projectId, status: WorkItemStatus.Canceled); // not counted

        var row = Assert.Single((await ListAsync(new ProjectFilter { PersonId = analyst })).Items);

        Assert.Equal(new WorkItemProgressDto(2, 1), row.WorkItems);
        Assert.Equal(ProjectStatusCategory.Started, row.StatusCategory);
        Assert.Equal(new UserSummaryDto(analyst, "Liste Analisti"), row.Owner);
    }
}
