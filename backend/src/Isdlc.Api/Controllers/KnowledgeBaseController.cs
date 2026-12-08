using Isdlc.Api.Common;
using Isdlc.Application.Common.Models;
using Isdlc.Application.KnowledgeBase;
using Isdlc.Application.KnowledgeBase.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>
/// The company's Bilgi Bankası: /api/v1/knowledge-base. Documents are added, indexed again and removed by company
/// administrators; anyone in the company lists, downloads and asks. Contract: docs/knowledge-base.md.
/// </summary>
public class KnowledgeBaseController(IKnowledgeBaseService knowledgeBaseService) : ApiControllerBase
{
    /// <summary>Room for the multipart envelope, so a file of the largest allowed size still gets its Turkish message.</summary>
    private const long MaxRequestBytes = KnowledgeDocumentRules.MaxBytes + 64 * 1024;

    /// <summary>What the page may offer: the service is on, the company allows questions, the user may manage documents.</summary>
    [HttpGet("status")]
    public Task<KnowledgeBaseStatusDto> Status(CancellationToken cancellationToken) =>
        knowledgeBaseService.GetStatusAsync(cancellationToken);

    [HttpGet("documents")]
    public Task<PagedResult<KnowledgeDocumentDto>> List(
        [FromQuery] PageRequest pageRequest, CancellationToken cancellationToken) =>
        knowledgeBaseService.ListAsync(pageRequest, cancellationToken);

    /// <summary>One .txt, .md or .docx file (at most 10 MB) in the form field "file", and an optional "title".</summary>
    [HttpPost("documents")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [ProducesResponseType<KnowledgeDocumentDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<KnowledgeDocumentDto>> Upload(
        IFormFile? file, [FromForm] string? title, CancellationToken cancellationToken)
    {
        await using var content = file?.OpenReadStream();
        var upload = file is null ? null : new KnowledgeDocumentUpload(file.FileName, file.Length, content!, title);

        var created = await knowledgeBaseService.UploadAsync(upload, cancellationToken);
        return Created($"/api/v1/knowledge-base/documents/{created.Id}", created);
    }

    /// <summary>Indexes the document's file again: after a failure, or when the embedding model changed.</summary>
    [HttpPost("documents/{id:int}/reindex")]
    [ProducesResponseType<KnowledgeDocumentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public Task<KnowledgeDocumentDto> Reindex(int id, CancellationToken cancellationToken) =>
        knowledgeBaseService.ReindexAsync(id, cancellationToken);

    /// <summary>Takes the document out of the list and the search; its record and file are kept.</summary>
    [HttpPost("documents/{id:int}/remove")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Remove(int id, CancellationToken cancellationToken)
    {
        await knowledgeBaseService.RemoveAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>The file itself, with its original name as the download name.</summary>
    [HttpGet("documents/{id:int}/file")]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Download(int id, CancellationToken cancellationToken)
    {
        var document = await knowledgeBaseService.OpenAsync(id, cancellationToken);
        return File(document.Content, document.ContentType, document.FileName);
    }

    /// <summary>An answer from the company's documents, with the passages it used. Nothing is saved.</summary>
    [HttpPost("ask")]
    [ProducesResponseType<KnowledgeAnswerDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public Task<KnowledgeAnswerDto> Ask(AskKnowledgeDto request, CancellationToken cancellationToken) =>
        knowledgeBaseService.AskAsync(request, cancellationToken);
}
