using System.Linq.Expressions;
using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Notifications;
using Isdlc.Application.Projects.Dtos;
using Isdlc.Application.WorkItems;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Projects;

public class ProjectService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    INotificationService notifications) : IProjectService
{
    /// <summary>The first try plus 3 retries when another request took the same Proje No at the same moment.</summary>
    private const int MaxCodeAttempts = 4;

    /// <summary>Work items that count towards progress: all but the canceled ones (İptal Edildi, Mükerrer).</summary>
    private static readonly WorkItemStatus[] CanceledItems = [WorkItemStatus.Canceled, WorkItemStatus.Duplicate];

    /// <summary>
    /// Projects an add-on can be opened on: requests that have been accepted (Planned, Active) or are closed.
    /// A request under review, a postponed, rejected, lost or redirected one, and an add-on itself cannot have add-ons.
    /// </summary>
    private static readonly Expression<Func<Project, bool>> AcceptsAddOns = p =>
        p.ParentProjectId == null && p.Kind == ProjectKind.Request
        && (p.Status == ProjectStatus.Planned || p.Status == ProjectStatus.Active || p.Status == ProjectStatus.Closed);

    public async Task<PagedResult<ProjectListItemDto>> ListAsync(
        ProjectFilter filter, PageRequest pageRequest, CancellationToken cancellationToken)
    {
        // One list for requests and projects (karar 17); improvement proposals have their own menu.
        var query = dbContext.Projects.AsNoTracking().Where(p => p.Kind == ProjectKind.Request);

        if (filter.Status is { Length: > 0 } statuses)
        {
            query = query.Where(p => statuses.Contains(p.Status));
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            // Proje No must match exactly ("14" does not find 114) and also finds the project's add-ons ("14 / EG-01");
            // the database collation ignores case, so "portal" also finds "Portal".
            var search = filter.Search.Trim();
            query = query.Where(p =>
                p.Code == search
                || (p.ParentProject != null && p.ParentProject.Code == search)
                || p.Name.Contains(search)
                || p.CustomerName.Contains(search));
        }

        if (filter.PersonId is { } personId)
        {
            query = query.Where(ProjectPeople.WorksOn(dbContext, personId));
        }

        if (filter.ParentProjectId is { } parentId)
        {
            query = query.Where(p => p.ParentProjectId == parentId);
        }

        if (filter.AcceptsAddOns == true)
        {
            query = query.Where(AcceptsAddOns);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            // Newest project first, by Proje No; an add-on sits with its project ("14 / EG-02", "14 / EG-01", "14").
            // Longer numbers first, so "1000" comes before "999".
            .OrderByDescending(p => (p.ParentProject != null ? p.ParentProject.Code : p.Code).Length)
            .ThenByDescending(p => p.ParentProject != null ? p.ParentProject.Code : p.Code)
            .ThenByDescending(p => p.Code.Length)
            .ThenByDescending(p => p.Code)
            .ApplyPaging(pageRequest)
            .Select(p => new ProjectListItemDto(
                p.Id,
                p.Code,
                p.Name,
                p.CustomerName,
                p.RequestType,
                p.Status,
                new WorkItemProgressDto(
                    dbContext.WorkItems.Count(w => w.ProjectId == p.Id && !CanceledItems.Contains(w.Status)),
                    dbContext.WorkItems.Count(w => w.ProjectId == p.Id && w.Status == WorkItemStatus.Done)),
                p.Owner != null ? new UserSummaryDto(p.Owner.Id, p.Owner.FullName) : null,
                p.Level,
                p.Priority,
                p.RequestDate,
                p.DueDate))
            .ToListAsync(cancellationToken);

        return new PagedResult<ProjectListItemDto>(items, totalCount);
    }

    public async Task<ProjectDto> GetAsync(int projectId, CancellationToken cancellationToken)
    {
        return await dbContext.Projects
            .AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(ToDto())
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Proje bulunamadı.");
    }

    public async Task<ProjectDto> CreateAsync(CreateProjectDto request, CancellationToken cancellationToken)
    {
        var userId = RequireSignedIn();

        // Opening a request needs the analysis permission (karar 19).
        if (!await dbContext.IsActiveUserWithAsync(userId, Permission.Analysis, cancellationToken))
        {
            throw new ForbiddenException(
                PermissionMessages.ForNewRequest(await dbContext.TenantAdminNamesAsync(cancellationToken)));
        }

        await ValidateOwnerAsync(request.OwnerId, cancellationToken);

        // An add-on (ek geliştirme) belongs to a project; every other request is a new project.
        var parent = request.ParentProjectId is { } parentId ? await FindAddOnParentAsync(parentId, cancellationToken) : null;

        var template = request.TemplateId is { } templateId ? await LoadTemplateAsync(templateId, cancellationToken) : null;

        // A new request is under review (karar 17a); its work is the milestones and work items added to it.
        var project = new Project
        {
            Kind = ProjectKind.Request, Status = ProjectStatusRules.InitialStatus, ParentProjectId = parent?.Id,
        };
        ApplyContent(project, request);
        await ApplyCustomValuesAsync(project, request, cancellationToken);
        dbContext.Projects.Add(project);

        // The template's records need the project's id, so they are a second save in the same transaction.
        await using var transaction = template is null
            ? null
            : await dbContext.Database.BeginTransactionAsync(cancellationToken);

        await SaveWithNewCodeAsync(project, parent is null
            ? async () => ProjectCodes.Format(ProjectCodes.NextNumber(await HighestCodeAsync(cancellationToken)))
            : async () => ProjectCodes.FormatAddOn(
                parent.Code, ProjectCodes.NextAddOnNumber(await HighestAddOnCodeAsync(parent.Id, cancellationToken))),
            cancellationToken);

        if (template is not null)
        {
            await ApplyTemplateAsync(project.Id, template, cancellationToken);
            await transaction!.CommitAsync(cancellationToken);
        }

        await NotifyOwnerAsync(project, previousOwnerId: null, userId, cancellationToken);

        return await GetAsync(project.Id, cancellationToken);
    }

    /// <summary>An active template of the company; otherwise a field error under the template choice.</summary>
    private async Task<ProjectTemplateContentDto> LoadTemplateAsync(int templateId, CancellationToken cancellationToken)
    {
        var json = await dbContext.ProjectTemplates.AsNoTracking()
            .Where(t => t.Id == templateId && t.IsActive)
            .Select(t => t.Content)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new FieldValidationException(new Dictionary<string, string[]>
            {
                ["templateId"] = ["Seçilen proje şablonu bulunamadı ya da pasif."],
            });
        return ProjectTemplateService.Read(json);
    }

    /// <summary>The template's milestones, work items, active labels and links on the new project (docs/work-items.md → 3.8).</summary>
    private async Task ApplyTemplateAsync(
        int projectId, ProjectTemplateContentDto content, CancellationToken cancellationToken)
    {
        var labels = await dbContext.Labels.AsNoTracking()
            .Select(l => new { l.Id, l.IsActive })
            .ToListAsync(cancellationToken);

        // Checked when saved; checked again in case the stored content was damaged since.
        if (ProjectTemplateRules.Validate(content, labels.Select(l => l.Id).ToHashSet()).Count > 0)
        {
            throw new BusinessRuleException(
                "Proje şablonu bozuk. Şirket yöneticisi şablonu açıp yeniden kaydetmelidir.");
        }

        var built = ProjectTemplateRules.Build(
            content, projectId, labels.Where(l => l.IsActive).Select(l => l.Id).ToHashSet());
        dbContext.Milestones.AddRange(built.Milestones);
        dbContext.WorkItems.AddRange(built.WorkItems);
        dbContext.WorkItemDependencies.AddRange(built.Links);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<ProjectDto> UpdateAsync(
        int projectId, UpdateProjectDto request, CancellationToken cancellationToken)
    {
        var userId = RequireSignedIn();

        var project = await dbContext.Projects.SingleOrDefaultAsync(p => p.Id == projectId, cancellationToken)
            ?? throw new NotFoundException("Proje bulunamadı.");

        // A postponed, closed, rejected, lost or redirected project keeps its information as it was (docs/work-items.md → 3.5).
        if (!ProjectStatusRules.TakesRecords(project.Status))
        {
            throw new ConflictException(ProjectAccess.NotWritableMessage);
        }

        // The record stays what it was opened as: a new project or an add-on of the same project.
        if (request.ParentProjectId != project.ParentProjectId)
        {
            throw new BusinessRuleException(project.ParentProjectId is null
                ? "Yeni yazılım projesi sonradan ek geliştirmeye çevrilemez."
                : "Ek geliştirmenin ait olduğu proje değiştirilemez.");
        }

        await ValidateOwnerAsync(request.OwnerId, cancellationToken);

        var previousOwnerId = project.OwnerId;
        ApplyContent(project, request);
        await ApplyCustomValuesAsync(project, request, cancellationToken);

        // A save at the same moment as another change to this project fails on RowVersion and returns 409.
        await dbContext.SaveChangesAsync(cancellationToken);
        await NotifyOwnerAsync(project, previousOwnerId, userId, cancellationToken);

        return await GetAsync(project.Id, cancellationToken);
    }

    // ---- Helpers ----

    private int RequireSignedIn() =>
        currentUser.UserId ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");

    /// <summary>Copies the editable fields. Required fields are guaranteed by the DTO's attributes.</summary>
    private static void ApplyContent(Project project, CreateProjectDto request)
    {
        project.Name = request.Name!.Trim();
        project.Description = request.Description!.Trim();
        project.Source = request.Source!.Value;
        project.RequestChannel = request.RequestChannel!.Value;
        project.RequestChannelOther = project.RequestChannel == RequestChannel.Other
            ? TrimToNull(request.RequestChannelOther)
            : null;
        project.RequestType = request.RequestType!.Value;
        project.CustomerName = request.CustomerName!.Trim();
        project.RequesterName = request.RequesterName!.Trim();
        project.RequesterContact = TrimToNull(request.RequesterContact);
        project.Notes = TrimToNull(request.Notes);
        project.OwnerId = request.OwnerId;
        project.RequestDate = request.RequestDate!.Value;
        project.DueDate = request.DueDate;
    }

    /// <summary>
    /// Checks the company's own fields against its active field definitions and keeps the new values (Faz 7 · A6);
    /// 400 with "customValues.{key}" errors. Values of inactive fields stay as they were.
    /// </summary>
    private async Task ApplyCustomValuesAsync(
        Project project, CreateProjectDto request, CancellationToken cancellationToken)
    {
        var fields = await dbContext.CustomFields.ActiveDefinitionsAsync(cancellationToken);
        var result = CustomValueRules.Apply(fields, project.CustomValues, request.CustomValues);
        if (!result.IsValid)
        {
            throw new FieldValidationException(result.Errors);
        }

        project.CustomValues = result.Json;
    }

    private static string? TrimToNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record AddOnParent(int Id, string Code);

    /// <summary>The project an add-on is opened on; 400 when it does not exist or cannot have add-ons.</summary>
    private async Task<AddOnParent> FindAddOnParentAsync(int parentId, CancellationToken cancellationToken)
    {
        var parent = await dbContext.Projects
            .AsNoTracking()
            .Where(p => p.Id == parentId)
            .Select(p => new { p.Id, p.Code, p.ParentProjectId, p.Kind })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException("Ek geliştirmenin ait olduğu proje bulunamadı.");

        if (parent.ParentProjectId is not null || parent.Kind != ProjectKind.Request)
        {
            throw new BusinessRuleException("Ek geliştirme yalnızca bir yeni yazılım projesine açılabilir.");
        }

        if (!await dbContext.Projects.Where(p => p.Id == parentId).AnyAsync(AcceptsAddOns, cancellationToken))
        {
            throw new BusinessRuleException(
                "Ek geliştirme yalnızca kabul edilmiş (Planlandı, Devam Ediyor) ya da tamamlanmış bir projeye açılabilir.");
        }

        return new AddOnParent(parent.Id, parent.Code);
    }

    /// <summary>
    /// The owner must be an active user (400); no permission is needed. Another company's user is not found, so they fail
    /// the same way.
    /// </summary>
    private async Task ValidateOwnerAsync(int? ownerId, CancellationToken cancellationToken)
    {
        if (ownerId is { } id && !await dbContext.Users.AnyAsync(u => u.Id == id && u.IsActive, cancellationToken))
        {
            throw new BusinessRuleException(ProjectPeople.InactiveOwnerMessage);
        }
    }

    /// <summary>
    /// Gives the record the next code and saves it. Codes come from "highest + 1", so two requests saved at the
    /// same moment can pick the same code; the unique index stops the second one, which then tries again with a
    /// new number. The user is never asked to resend the form.
    /// </summary>
    private async Task SaveWithNewCodeAsync(
        Project project, Func<Task<string>> nextCode, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            project.Code = await nextCode();

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateException)
            {
                if (!await IsCodeTakenAsync(project.Code, cancellationToken))
                {
                    throw; // Not a code clash: let the real error through.
                }
                if (attempt == MaxCodeAttempts)
                {
                    throw new ConflictException("Proje bu arada değiştirildi. Sayfayı yenileyin.");
                }
                // Otherwise loop: pick the next free number and try again.
            }
        }
    }

    /// <summary>
    /// Highest Proje No among the requests that are not add-ons; add-ons and improvement proposals number their records
    /// their own way. Longer numbers first, so "1000" comes before "999".
    /// </summary>
    private Task<string?> HighestCodeAsync(CancellationToken cancellationToken)
    {
        return dbContext.Projects
            .AsNoTracking()
            // Only plain numbers count; a record with any other code (e.g. written by hand) is ignored.
            .Where(p => p.Kind == ProjectKind.Request && p.ParentProjectId == null
                && !EF.Functions.Like(p.Code, "%[^0-9]%"))
            .OrderByDescending(p => p.Code.Length)
            .ThenByDescending(p => p.Code)
            .Select(p => p.Code)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>The highest add-on code of the project. Longer codes first, so "EG-100" comes before "EG-99".</summary>
    private Task<string?> HighestAddOnCodeAsync(int parentId, CancellationToken cancellationToken) =>
        dbContext.Projects
            .AsNoTracking()
            .Where(p => p.ParentProjectId == parentId)
            .OrderByDescending(p => p.Code.Length)
            .ThenByDescending(p => p.Code)
            .Select(p => p.Code)
            .FirstOrDefaultAsync(cancellationToken);

    private Task<bool> IsCodeTakenAsync(string code, CancellationToken cancellationToken) =>
        dbContext.Projects.AsNoTracking().AnyAsync(p => p.Code == code, cancellationToken);

    /// <summary>Tells the new owner about the project (not when they made the change themselves).</summary>
    private async Task NotifyOwnerAsync(
        Project project, int? previousOwnerId, int actingUserId, CancellationToken cancellationToken)
    {
        if (project.OwnerId is { } ownerId && ownerId != previousOwnerId && ownerId != actingUserId)
        {
            await notifications.NotifyUsersAsync([ownerId], project.Id,
                $"{project.Code} · {project.Name} projesinin sorumlusu oldunuz.", cancellationToken);
        }
    }

    private Expression<Func<Project, ProjectDto>> ToDto() =>
        p => new ProjectDto(
            p.Id,
            p.Code,
            p.Name,
            p.Description,
            p.ParentProject != null
                ? new ParentProjectDto(p.ParentProject.Id, p.ParentProject.Code, p.ParentProject.Name)
                : null,
            p.Source,
            p.RequestChannel,
            p.RequestChannelOther,
            p.RequestType,
            p.CustomerName,
            p.RequesterName,
            p.RequesterContact,
            p.Notes,
            p.Kind,
            p.Status,
            p.Owner != null ? new UserSummaryDto(p.Owner.Id, p.Owner.FullName) : null,
            p.Level,
            p.Priority,
            p.RequestDate,
            p.DueDate,
            dbContext.Users
                .Where(u => u.Id == p.CreatedById)
                .Select(u => new UserSummaryDto(u.Id, u.FullName))
                .First(),
            p.CreatedAt,
            p.UpdatedAt,
            CustomValueRules.Read(p.CustomValues));
}
