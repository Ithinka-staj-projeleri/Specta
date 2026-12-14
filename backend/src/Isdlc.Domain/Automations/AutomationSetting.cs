using Isdlc.Domain.Common;

namespace Isdlc.Domain.Automations;

/// <summary>
/// Whether an automation is on in a company; no row means off. Changed only by the company administrator. Not audited:
/// who changed it last is kept here.
/// </summary>
public class AutomationSetting : ITenantOwned
{
    public int Id { get; set; }

    public int TenantId { get; set; }

    public AutomationKind Kind { get; set; }

    public bool IsEnabled { get; set; }

    /// <summary>UTC.</summary>
    public DateTime UpdatedAt { get; set; }
    public int UpdatedById { get; set; }
}
