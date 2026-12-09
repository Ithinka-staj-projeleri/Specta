using Isdlc.Application.Requirements.Dtos;

namespace Isdlc.Application.Requirements;

/// <summary>
/// The company's requirement types (Gereksinim türleri). Everyone reads them; only the company administrator adds and
/// edits them. Errors: 403 not an administrator, 404 type missing, 409 name taken.
/// </summary>
public interface IRequirementTypeService
{
    /// <summary>By name; activeOnly leaves out the inactive ones (for giving a type to a requirement).</summary>
    Task<IReadOnlyList<RequirementTypeDto>> ListAsync(bool activeOnly, CancellationToken cancellationToken);

    Task<RequirementTypeDto> CreateAsync(CreateRequirementTypeDto request, CancellationToken cancellationToken);

    Task<RequirementTypeDto> UpdateAsync(int id, UpdateRequirementTypeDto request, CancellationToken cancellationToken);
}
