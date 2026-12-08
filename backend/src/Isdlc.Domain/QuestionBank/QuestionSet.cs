using Isdlc.Domain.Common;

namespace Isdlc.Domain.QuestionBank;

/// <summary>
/// One of the company's forms (request analysis, risk analysis, internal approval).
/// Reference data: loaded from Seed/question-sets/{code}.json, never changed by users, not audited.
/// Rules: docs/question-bank-api.md
/// </summary>
public class QuestionSet : ITenantOwned
{
    public const int BandsMaxLength = 4000;

    public int Id { get; set; }

    public int TenantId { get; set; }

    /// <summary>"request-analysis", "risk-analysis", "internal-approval".</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>The template (Seed/ file code) this copy came from; empty for a record the company added itself.</summary>
    public string? TemplateCode { get; set; }

    /// <summary>The company changed this copy; the startup sync no longer follows the template (docs/multi-tenancy.md → Seed).</summary>
    public bool IsCustomized { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>The form it comes from: "ISDLC-Form-Analiz-014".</summary>
    public string SourceDocument { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    /// <summary>
    /// The form's own thresholds as JSON (risk degrees); read by the form's rule class, not here.
    /// Null for forms without thresholds.
    /// </summary>
    public string? Bands { get; set; }

    public List<Question> Questions { get; set; } = [];

    /// <summary>The options every question of the set is answered with.</summary>
    public List<QuestionOption> Options { get; set; } = [];
}
