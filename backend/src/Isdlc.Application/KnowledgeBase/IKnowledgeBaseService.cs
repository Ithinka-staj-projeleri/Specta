using Isdlc.Application.Common.Models;
using Isdlc.Application.KnowledgeBase.Dtos;

namespace Isdlc.Application.KnowledgeBase;

/// <summary>The company's Bilgi Bankası: documents and questions about them. Contract: docs/knowledge-base.md.</summary>
public interface IKnowledgeBaseService
{
    Task<KnowledgeBaseStatusDto> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>The company's documents (not removed), newest first. Anyone in the company.</summary>
    Task<PagedResult<KnowledgeDocumentDto>> ListAsync(PageRequest pageRequest, CancellationToken cancellationToken);

    /// <summary>Saves the file and indexes its text. Company administrator only.</summary>
    Task<KnowledgeDocumentDto> UploadAsync(KnowledgeDocumentUpload? upload, CancellationToken cancellationToken);

    /// <summary>Indexes the document's file again (after a failure or a model change). Company administrator only.</summary>
    Task<KnowledgeDocumentDto> ReindexAsync(int id, CancellationToken cancellationToken);

    /// <summary>Takes the document out of the list and the search; its record and file are kept. Company administrator only.</summary>
    Task RemoveAsync(int id, CancellationToken cancellationToken);

    /// <summary>The file itself, so an answer's source can be read in full. Anyone in the company.</summary>
    Task<KnowledgeDocumentFile> OpenAsync(int id, CancellationToken cancellationToken);

    /// <summary>An answer from the company's documents. Anyone in the company; the company's AI switches apply.</summary>
    Task<KnowledgeAnswerDto> AskAsync(AskKnowledgeDto request, CancellationToken cancellationToken);
}
