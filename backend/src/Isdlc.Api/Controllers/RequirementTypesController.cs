using Isdlc.Api.Common;
using Isdlc.Application.Requirements;
using Isdlc.Application.Requirements.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>The company's requirement types: /api/v1/requirement-types. Contract: docs/requirements-documents-api.md</summary>
public class RequirementTypesController(IRequirementTypeService requirementTypeService) : ApiControllerBase
{
    /// <summary>?activeOnly=true for giving a type to a requirement.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<RequirementTypeDto>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<RequirementTypeDto>> List(
        [FromQuery] bool activeOnly, CancellationToken cancellationToken)
    {
        return await requirementTypeService.ListAsync(activeOnly, cancellationToken);
    }

    [HttpPost]
    [ProducesResponseType<RequirementTypeDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RequirementTypeDto>> Create(
        CreateRequirementTypeDto request, CancellationToken cancellationToken)
    {
        var created = await requirementTypeService.CreateAsync(request, cancellationToken);
        return Created($"/api/v1/requirement-types/{created.Id}", created);
    }

    [HttpPut("{id:int}")]
    [ProducesResponseType<RequirementTypeDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<RequirementTypeDto> Update(
        int id, UpdateRequirementTypeDto request, CancellationToken cancellationToken)
    {
        return await requirementTypeService.UpdateAsync(id, request, cancellationToken);
    }
}
