using Isdlc.Api.Common;
using Isdlc.Application.Agents.Dtos;
using Isdlc.Application.WorkItems;
using Isdlc.Application.WorkItems.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>
/// The company's project templates: /api/v1/project-templates. Everyone reads; the company administrator writes.
/// Contract: docs/work-items.md → 4.6
/// </summary>
public class ProjectTemplatesController(
    IProjectTemplateService templateService, ITemplateImportService importService) : ApiControllerBase
{
    private const long MaxEddxRequestBytes = TemplateDraftLimits.MaxFileBytes + 64 * 1024;

    /// <summary>
    /// The pages of an Edraw flow diagram (.eddx, multipart field "file"), to pick the flow to import. The file is read
    /// here and not kept. Company administrators only.
    /// </summary>
    [HttpPost("eddx/pages")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxEddxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxEddxRequestBytes)]
    [ProducesResponseType<IReadOnlyList<EddxPageDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IReadOnlyList<EddxPageDto>> EddxPages(IFormFile? file, CancellationToken cancellationToken)
    {
        await using var content = file?.OpenReadStream();
        return await importService.ListPagesAsync(content, file?.FileName, file?.Length ?? 0, cancellationToken);
    }

    /// <summary>
    /// One page of the diagram as a draft for the template editor: its steps, order and links from the file, milestones
    /// and approvals from the AI service when the company allows it. Nothing is saved. Company administrators only.
    /// </summary>
    [HttpPost("eddx/draft")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxEddxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxEddxRequestBytes)]
    [ProducesResponseType<TemplateDraftDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<TemplateDraftDto> EddxDraft(
        IFormFile? file, [FromForm] int page, CancellationToken cancellationToken)
    {
        await using var content = file?.OpenReadStream();
        return await importService.DraftAsync(content, file?.FileName, file?.Length ?? 0, page, cancellationToken);
    }

    /// <summary>By name; ?activeOnly=true for the new project form. Not paged: a company has few templates.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ProjectTemplateListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<ProjectTemplateListItemDto>> List(
        [FromQuery] bool activeOnly, CancellationToken cancellationToken)
    {
        return await templateService.ListAsync(activeOnly, cancellationToken);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType<ProjectTemplateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ProjectTemplateDto> Get(int id, CancellationToken cancellationToken)
    {
        return await templateService.GetAsync(id, cancellationToken);
    }

    [HttpPost]
    [ProducesResponseType<ProjectTemplateDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectTemplateDto>> Create(
        SaveProjectTemplateDto request, CancellationToken cancellationToken)
    {
        var created = await templateService.CreateAsync(request, cancellationToken);
        return Created($"/api/v1/project-templates/{created.Id}", created);
    }

    /// <summary>The whole template, the active flag included.</summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType<ProjectTemplateDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ProjectTemplateDto> Update(
        int id, SaveProjectTemplateDto request, CancellationToken cancellationToken)
    {
        return await templateService.UpdateAsync(id, request, cancellationToken);
    }

    /// <summary>A new template from the project's milestones and work items; assignees, due dates and statuses are left out.</summary>
    [HttpPost("from-project/{projectId:int}")]
    [ProducesResponseType<ProjectTemplateDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ProjectTemplateDto>> FromProject(
        int projectId, TemplateFromProjectDto request, CancellationToken cancellationToken)
    {
        var created = await templateService.CreateFromProjectAsync(projectId, request, cancellationToken);
        return Created($"/api/v1/project-templates/{created.Id}", created);
    }
}
