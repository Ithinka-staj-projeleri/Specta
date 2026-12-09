using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Risks.Dtos;
using Isdlc.Application.Tenants;
using Isdlc.Domain.Risks;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Risks;

public class RiskCategoryService(IApplicationDbContext dbContext, ICurrentUserService currentUser)
    : IRiskCategoryService
{
    public const string NameTaken = "Bu adla bir risk kategorisi zaten var.";

    public async Task<IReadOnlyList<RiskCategoryDto>> ListAsync(bool activeOnly, CancellationToken cancellationToken)
    {
        RequireSignedIn();

        return await dbContext.RiskCategories
            .AsNoTracking()
            .Where(c => !activeOnly || c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new RiskCategoryDto(c.Id, c.Name, c.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<RiskCategoryDto> CreateAsync(
        CreateRiskCategoryDto request, CancellationToken cancellationToken)
    {
        EnsureTenantAdmin();

        var category = new RiskCategory();
        await ApplyAsync(category, request, cancellationToken);
        dbContext.RiskCategories.Add(category);

        // Two administrators adding the same name at once: the unique index refuses the second.
        await dbContext.SaveChangesAsync(cancellationToken);

        return new RiskCategoryDto(category.Id, category.Name, category.IsActive);
    }

    public async Task<RiskCategoryDto> UpdateAsync(
        int id, UpdateRiskCategoryDto request, CancellationToken cancellationToken)
    {
        EnsureTenantAdmin();

        var category = await dbContext.RiskCategories.SingleOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new NotFoundException("Risk kategorisi bulunamadı.");

        await ApplyAsync(category, request, cancellationToken);
        // [Required] on the DTO guarantees a value.
        category.IsActive = request.IsActive!.Value;
        await dbContext.SaveChangesAsync(cancellationToken);

        return new RiskCategoryDto(category.Id, category.Name, category.IsActive);
    }

    private async Task ApplyAsync(RiskCategory category, CreateRiskCategoryDto request, CancellationToken cancellationToken)
    {
        // [Required] on the DTO guarantees a value.
        var name = request.Name!.Trim();
        if (name.Length == 0)
        {
            throw new FieldValidationException(new Dictionary<string, string[]> { ["name"] = ["Kategori adı zorunludur."] });
        }

        if (await dbContext.RiskCategories.AnyAsync(c => c.Name == name && c.Id != category.Id, cancellationToken))
        {
            throw new ConflictException(NameTaken);
        }

        category.Name = name;
    }

    private int RequireSignedIn() =>
        currentUser.UserId ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");

    /// <summary>A Platform Administrator has no company, so is refused like any non-admin.</summary>
    private void EnsureTenantAdmin()
    {
        RequireSignedIn();
        if (!currentUser.IsTenantAdmin || currentUser.TenantId is null)
        {
            throw new ForbiddenException(TenantSettingsService.TenantAdminRequired);
        }
    }
}
