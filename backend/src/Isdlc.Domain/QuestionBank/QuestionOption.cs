using Isdlc.Domain.Common;

namespace Isdlc.Domain.QuestionBank;

/// <summary>
/// A possible answer, shared by every question of the set ("Yanıtlandı", "Risk Var"…). Reference data (seeded, not audited).
/// </summary>
public class QuestionOption : ITenantOwned
{
    public int Id { get; set; }

    public int TenantId { get; set; }

    public int QuestionSetId { get; set; }
    public QuestionSet QuestionSet { get; set; } = null!;

    /// <summary>Permanent key: "{set}/{code}".</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>The label exactly as on the form.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>What it means for counts and results.</summary>
    public OptionMeaning? Meaning { get; set; }

    /// <summary>Probability and severity are entered with this answer (risk analysis: "Risk Var", "Belirsiz").</summary>
    public bool IsScored { get; set; }

    /// <summary>The form expects an explanation with this answer; missing ones are counted, not refused.</summary>
    public bool RequiresNote { get; set; }

    public int Order { get; set; }
}
