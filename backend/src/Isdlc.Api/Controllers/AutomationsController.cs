using Isdlc.Api.Common;
using Isdlc.Application.Automations;
using Isdlc.Application.Automations.Dtos;
using Isdlc.Application.Common.Models;
using Isdlc.Domain.Automations;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>The "Otomasyonlar" menu: /api/v1/automations. Contract: docs/automations.md → 5.</summary>
public class AutomationsController(IAutomationService service) : ApiControllerBase
{
    /// <summary>The catalog with the company's switches and this month's counts.</summary>
    [HttpGet]
    [ProducesResponseType<AutomationListDto>(StatusCodes.Status200OK)]
    public async Task<AutomationListDto> List(CancellationToken cancellationToken)
    {
        return await service.ListAsync(cancellationToken);
    }

    /// <summary>Switches one automation on or off (company administrator).</summary>
    [HttpPut("{kind}")]
    [ProducesResponseType<AutomationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<AutomationDto> Set(AutomationKind kind, SetAutomationDto request, CancellationToken cancellationToken)
    {
        return await service.SetEnabledAsync(kind, request.IsEnabled, cancellationToken);
    }

    /// <summary>"Çalıştırmalar": the company's runs, newest first (?kind=RequestTriage for one automation).</summary>
    [HttpGet("runs")]
    [ProducesResponseType<PagedResult<AutomationRunDto>>(StatusCodes.Status200OK)]
    public async Task<PagedResult<AutomationRunDto>> ListRuns(
        [FromQuery] AutomationKind? kind, [FromQuery] PageRequest pageRequest, CancellationToken cancellationToken)
    {
        return await service.ListRunsAsync(kind, pageRequest, cancellationToken);
    }
}
