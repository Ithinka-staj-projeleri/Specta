using Isdlc.Api.Common;
using Isdlc.Application.Risks;
using Isdlc.Application.Risks.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>The company's risk categories: /api/v1/risk-categories. Contract: docs/risks-api.md</summary>
public class RiskCategorysController(IRiskCategoryService riskCategoryService) : ApiControllerBase
{
    /// <summary>?activeOnly=true for giving a category to a risk.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<RiskCategoryDto>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<RiskCategoryDto>> List(
        [FromQuery] bool activeOnly, CancellationToken cancellationToken)
    {
        return await riskCategoryService.ListAsync(activeOnly, cancellationToken);
    }

    [HttpPost]
    [ProducesResponseType<RiskCategoryDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RiskCategoryDto>> Create(
        CreateRiskCategoryDto request, CancellationToken cancellationToken)
    {
        var created = await riskCategoryService.CreateAsync(request, cancellationToken);
        return Created($"/api/v1/risk-categories/{created.Id}", created);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType<RiskCategoryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<RiskCategoryDto> Update(
        int id, UpdateRiskCategoryDto request, CancellationToken cancellationToken)
    {
        return await riskCategoryService.UpdateAsync(id, request, cancellationToken);
    }
}
