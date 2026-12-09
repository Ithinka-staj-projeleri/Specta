using Isdlc.Application.Risks.Dtos;

namespace Isdlc.Application.Risks;

/// <summary>
/// The company's risk categories (Risk kategorileri). Everyone reads them; only the company administrator adds and
/// edits them. Errors: 403 not an administrator, 404 category missing, 409 name taken.
/// </summary>
public interface IRiskCategoryService
{
    /// <summary>By name; activeOnly leaves out the inactive ones (for giving a category to a risk).</summary>
    Task<IReadOnlyList<RiskCategoryDto>> ListAsync(bool activeOnly, CancellationToken cancellationToken);

    Task<RiskCategoryDto> CreateAsync(CreateRiskCategoryDto request, CancellationToken cancellationToken);

    Task<RiskCategoryDto> UpdateAsync(int id, UpdateRiskCategoryDto request, CancellationToken cancellationToken);
}
