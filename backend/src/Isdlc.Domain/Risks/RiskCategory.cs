using Isdlc.Domain.Common;

namespace Isdlc.Domain.Risks;

/// <summary>
/// Risk kategorisi: defined by the company (e.g. Teknik, Takvim, Tedarikçi) and given to its risks.
/// Never deleted; made inactive instead: an inactive category is not given to new risks but stays on the old ones.
/// Not a project record, so it is not audited.
/// </summary>
public class RiskCategory : AuditableEntity, ITenantOwned
{
    public const int MaxNameLength = 50;

    public int Id { get; set; }

    public int TenantId { get; set; }

    /// <summary>Unique within the company.</summary>
    public string Name { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}
