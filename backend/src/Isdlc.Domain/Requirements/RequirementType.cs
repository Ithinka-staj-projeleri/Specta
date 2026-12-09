using Isdlc.Domain.Common;

namespace Isdlc.Domain.Requirements;

/// <summary>
/// Gereksinim türü: defined by the company (e.g. Özellik, User Story, İş kuralı) and given to its requirements.
/// Never deleted; made inactive instead: an inactive type is not given to new requirements but stays on the old ones.
/// Not a project record, so it is not audited.
/// </summary>
public class RequirementType : AuditableEntity, ITenantOwned
{
    public const int MaxNameLength = 50;

    public int Id { get; set; }

    public int TenantId { get; set; }

    /// <summary>Unique within the company.</summary>
    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}
