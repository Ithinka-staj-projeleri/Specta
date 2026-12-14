using Isdlc.Application.Automations.Dtos;
using Isdlc.Application.Common.Models;
using Isdlc.Domain.Automations;

namespace Isdlc.Application.Automations;

/// <summary>The "Otomasyonlar" menu (docs/automations.md → 5): everyone sees it, only the company administrator switches.</summary>
public interface IAutomationService
{
    Task<AutomationListDto> ListAsync(CancellationToken cancellationToken);

    /// <summary>Switches one automation on or off (company administrator, 403 otherwise).</summary>
    Task<AutomationDto> SetEnabledAsync(AutomationKind kind, bool isEnabled, CancellationToken cancellationToken);

    /// <summary>The company's runs, newest first; only one automation's when kind is given.</summary>
    Task<PagedResult<AutomationRunDto>> ListRunsAsync(
        AutomationKind? kind, PageRequest pageRequest, CancellationToken cancellationToken);
}
