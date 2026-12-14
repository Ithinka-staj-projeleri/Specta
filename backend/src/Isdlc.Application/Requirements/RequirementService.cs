using System.Linq.Expressions;
using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.OpenIssues;
using Isdlc.Application.Requirements.Dtos;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Requirements;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Requirements;

public class RequirementService(IApplicationDbContext dbContext, ICurrentUserService currentUser) : IRequirementService
{
    public const string CodePrefix = "GR";

    /// <summary>Work items that do not count in a requirement's progress.</summary>
    private static readonly WorkItemStatus[] NotCounted = [WorkItemStatus.Canceled, WorkItemStatus.Duplicate];

    /// <summary>
    /// Not turned into work yet: no work item that counts (canceled and duplicate ones do not). The requirement list's
    /// "Görevi olmayanlar" filter and the dashboard use the same rule (docs/work-items.md → 3.6a).
    /// </summary>
    public static readonly Expression<Func<Requirement, bool>> HasNoWorkItems =
        r => !r.WorkItems.Any(w => !NotCounted.Contains(w.Status));

    public async Task<PagedResult<RequirementListItemDto>> ListAsync(
        int projectId, RequirementFilter filter, PageRequest pageRequest, CancellationToken cancellationToken)
    {
        await dbContext.GetProjectAsync(projectId, cancellationToken);

        var query = dbContext.Requirements.AsNoTracking().Where(x => x.ProjectId == projectId);

        if (filter.Status is { } status)
        {
            query = query.Where(x => x.Status == status);
        }

        if (filter.TypeId is { } typeId)
        {
            query = query.Where(x => x.TypeId == typeId);
        }

        if (filter.Priority is { } priority)
        {
            query = query.Where(x => x.Priority == priority);
        }

        if (OpenIssueRules.Clean(filter.Search) is { } search)
        {
            query = query.Where(x => x.Code.Contains(search) || x.Title.Contains(search));
        }

        if (filter.WithoutWorkItems)
        {
            query = query.Where(HasNoWorkItems);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(x => x.Status == RequirementStatus.Cancelled ? 1 : 0)
            // Shorter codes first, so GR-999 comes before GR-1000.
            .ThenBy(x => x.Code.Length)
            .ThenBy(x => x.Code)
            .ApplyPaging(pageRequest)
            .Select(x => new RequirementListItemDto(
                x.Id, x.Code, x.TypeId, x.Type != null ? x.Type.Name : null, x.Title, x.Priority, x.Status,
                new RequirementProgressDto(
                    x.WorkItems.Count(w => !NotCounted.Contains(w.Status)),
                    x.WorkItems.Count(w => w.Status == WorkItemStatus.Done))))
            .ToListAsync(cancellationToken);

        return new PagedResult<RequirementListItemDto>(items, totalCount);
    }

    public async Task<RequirementDto> GetAsync(int projectId, int requirementId, CancellationToken cancellationToken)
    {
        await dbContext.GetProjectAsync(projectId, cancellationToken);

        return await dbContext.Requirements
            .AsNoTracking()
            .Where(x => x.ProjectId == projectId && x.Id == requirementId)
            .Select(ToDto())
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Gereksinim bulunamadı.");
    }

    public async Task<RequirementDto> CreateAsync(
        int projectId, CreateRequirementDto request, CancellationToken cancellationToken)
    {
        RequireSignedIn();
        await dbContext.GetWritableProjectAsync(projectId, cancellationToken);

        var number = await dbContext.Requirements
            .Where(x => x.ProjectId == projectId)
            .Select(x => x.Code)
            .NextNumberAsync(cancellationToken);

        var requirement = new Requirement
        {
            ProjectId = projectId,
            Code = OpenIssueRules.FormatCode(CodePrefix, number),
            Status = RequirementStatus.Draft,
        };
        await ApplyContentAsync(requirement, request, cancellationToken);
        dbContext.Requirements.Add(requirement);

        await SaveNewAsync(requirement, cancellationToken);

        return await GetAsync(projectId, requirement.Id, cancellationToken);
    }

    public async Task<RequirementDto> UpdateAsync(
        int projectId, int requirementId, UpdateRequirementDto request, CancellationToken cancellationToken)
    {
        RequireSignedIn();
        await dbContext.GetWritableProjectAsync(projectId, cancellationToken);
        var requirement = await LoadForUpdateAsync(projectId, requirementId, cancellationToken);

        await ApplyContentAsync(requirement, request, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return await GetAsync(projectId, requirement.Id, cancellationToken);
    }

    public async Task<RequirementDto> UpdateStatusAsync(
        int projectId, int requirementId, UpdateRequirementStatusDto request, CancellationToken cancellationToken)
    {
        RequireSignedIn();
        await dbContext.GetWritableProjectAsync(projectId, cancellationToken);
        var requirement = await LoadForUpdateAsync(projectId, requirementId, cancellationToken);

        // [Required] on the DTO guarantees a value.
        requirement.Status = request.Status!.Value;
        await dbContext.SaveChangesAsync(cancellationToken);

        return await GetAsync(projectId, requirement.Id, cancellationToken);
    }

    // ---- Helpers ----

    private int RequireSignedIn() =>
        currentUser.UserId ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");

    private async Task<Requirement> LoadForUpdateAsync(
        int projectId, int requirementId, CancellationToken cancellationToken) =>
        await dbContext.Requirements.SingleOrDefaultAsync(
            x => x.ProjectId == projectId && x.Id == requirementId, cancellationToken)
        ?? throw new NotFoundException("Gereksinim bulunamadı.");

    public const string TypeNotAvailable = "Seçilen gereksinim türü bulunamadı ya da pasif.";

    private async Task ApplyContentAsync(
        Requirement requirement, CreateRequirementDto request, CancellationToken cancellationToken)
    {
        // A newly chosen type must be one of the company's active types (another company's is not found);
        // a type made inactive later may stay on the requirement.
        if (request.TypeId is { } typeId && typeId != requirement.TypeId
            && !await dbContext.RequirementTypes.AnyAsync(t => t.Id == typeId && t.IsActive, cancellationToken))
        {
            throw new FieldValidationException(new Dictionary<string, string[]> { ["typeId"] = [TypeNotAvailable] });
        }

        // [Required] on the DTO guarantees Title and Priority.
        var title = request.Title!.Trim();
        if (title.Length == 0)
        {
            throw new BusinessRuleException("Başlık boş olamaz.");
        }

        requirement.TypeId = request.TypeId;
        requirement.Title = title;
        requirement.Description = OpenIssueRules.Clean(request.Description);
        requirement.AcceptanceCriteria = OpenIssueRules.Clean(request.AcceptanceCriteria);
        requirement.Priority = request.Priority!.Value;
    }

    /// <summary>
    /// Saves a new record. Codes come from "highest + 1", so two records saved at the same moment
    /// can get the same code; the unique index stops the second one and the user is asked to try again.
    /// </summary>
    private async Task SaveNewAsync(Requirement requirement, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            var codeTaken = await dbContext.Requirements
                .AsNoTracking()
                .AnyAsync(x => x.ProjectId == requirement.ProjectId && x.Code == requirement.Code, cancellationToken);

            if (codeTaken)
            {
                throw new ConflictException("Kayıt numarası çakıştı. Lütfen tekrar deneyin.");
            }

            throw;
        }
    }

    private Expression<Func<Requirement, RequirementDto>> ToDto() =>
        x => new RequirementDto(
            x.Id,
            x.ProjectId,
            x.Code,
            x.TypeId,
            x.Type != null ? x.Type.Name : null,
            x.Title,
            x.Description,
            x.AcceptanceCriteria,
            x.Priority,
            x.Status,
            dbContext.Users
                .Where(u => u.Id == x.CreatedById)
                .Select(u => new UserSummaryDto(u.Id, u.FullName))
                .First(),
            x.CreatedAt,
            x.UpdatedAt,
            new RequirementProgressDto(
                x.WorkItems.Count(w => !NotCounted.Contains(w.Status)),
                x.WorkItems.Count(w => w.Status == WorkItemStatus.Done)),
            x.WorkItems
                .OrderBy(w => w.Code.Length).ThenBy(w => w.Code)
                .Select(w => new WorkItemLinkDto(w.Id, w.Code, w.Title, w.Status))
                .ToList());
}
