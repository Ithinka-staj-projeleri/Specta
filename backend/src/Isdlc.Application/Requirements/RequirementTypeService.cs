using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Requirements.Dtos;
using Isdlc.Application.Tenants;
using Isdlc.Domain.Requirements;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Requirements;

public class RequirementTypeService(IApplicationDbContext dbContext, ICurrentUserService currentUser)
    : IRequirementTypeService
{
    public const string NameTaken = "Bu adla bir gereksinim türü zaten var.";

    public async Task<IReadOnlyList<RequirementTypeDto>> ListAsync(bool activeOnly, CancellationToken cancellationToken)
    {
        RequireSignedIn();

        return await dbContext.RequirementTypes
            .AsNoTracking()
            .Where(t => !activeOnly || t.IsActive)
            .OrderBy(t => t.Name)
            .Select(t => new RequirementTypeDto(t.Id, t.Name, t.IsActive))
            .ToListAsync(cancellationToken);
    }

    public async Task<RequirementTypeDto> CreateAsync(
        CreateRequirementTypeDto request, CancellationToken cancellationToken)
    {
        EnsureTenantAdmin();

        var type = new RequirementType();
        await ApplyAsync(type, request, cancellationToken);
        dbContext.RequirementTypes.Add(type);

        // Two administrators adding the same name at once: the unique index refuses the second.
        await dbContext.SaveChangesAsync(cancellationToken);

        return new RequirementTypeDto(type.Id, type.Name, type.IsActive);
    }

    public async Task<RequirementTypeDto> UpdateAsync(
        int id, UpdateRequirementTypeDto request, CancellationToken cancellationToken)
    {
        EnsureTenantAdmin();

        var type = await dbContext.RequirementTypes.SingleOrDefaultAsync(t => t.Id == id, cancellationToken)
            ?? throw new NotFoundException("Gereksinim türü bulunamadı.");

        await ApplyAsync(type, request, cancellationToken);
        // [Required] on the DTO guarantees a value.
        type.IsActive = request.IsActive!.Value;
        await dbContext.SaveChangesAsync(cancellationToken);

        return new RequirementTypeDto(type.Id, type.Name, type.IsActive);
    }

    private async Task ApplyAsync(RequirementType type, CreateRequirementTypeDto request, CancellationToken cancellationToken)
    {
        // [Required] on the DTO guarantees a value.
        var name = request.Name!.Trim();
        if (name.Length == 0)
        {
            throw new FieldValidationException(new Dictionary<string, string[]> { ["name"] = ["Tür adı zorunludur."] });
        }

        if (await dbContext.RequirementTypes.AnyAsync(t => t.Name == name && t.Id != type.Id, cancellationToken))
        {
            throw new ConflictException(NameTaken);
        }

        type.Name = name;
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
