using Isdlc.Application.Agents.Dtos;
using Isdlc.Application.WorkItems.Dtos;

namespace Isdlc.Application.WorkItems;

/// <summary>Project templates from .eddx flow diagrams. Contract: docs/work-items.md → "Akış şemasından şablon (.eddx)".</summary>
public interface ITemplateImportService
{
    /// <summary>The file's pages, to pick the flow that becomes a template. Nothing is kept.</summary>
    Task<IReadOnlyList<EddxPageDto>> ListPagesAsync(
        Stream? file, string? fileName, long length, CancellationToken cancellationToken);

    /// <summary>The page as a draft for the template editor; nothing is saved.</summary>
    Task<TemplateDraftDto> DraftAsync(
        Stream? file, string? fileName, long length, int pageNumber, CancellationToken cancellationToken);
}
