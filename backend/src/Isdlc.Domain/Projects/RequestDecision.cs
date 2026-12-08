using Isdlc.Domain.Common;

namespace Isdlc.Domain.Projects;

/// <summary>
/// A rejection or postponement of a request: the decision, its date and why (Talep Ret / Erteleme).
/// Written when the project is rejected or postponed (Onay) and never edited; who and when are its audit fields.
/// A request can collect several (postponed, taken back, then rejected). Contract: docs/work-items.md → 4.7.
/// </summary>
public class RequestDecision : AuditableEntity, IAudited, IProjectRecord, ITenantOwned
{
    public int Id { get; set; }

    public int TenantId { get; set; }

    public int ProjectId { get; set; }
    public Project Project { get; set; } = null!;


    public RequestDecisionKind Decision { get; set; }

    public DateOnly DecisionDate { get; set; }

    /// <summary>Gerekçe açıklaması.</summary>
    public string Explanation { get; set; } = string.Empty;

    /// <summary>Yeniden değerlendirme tarihi: only for a postponement.</summary>
    public DateOnly? ReevaluationDate { get; set; }
}

public enum RequestDecisionKind
{
    Reject,
    Postpone,
}
