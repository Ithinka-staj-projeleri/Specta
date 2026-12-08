using System.ComponentModel.DataAnnotations;
using Isdlc.Application.Common.Models;
using Isdlc.Domain.KnowledgeBase;

namespace Isdlc.Application.KnowledgeBase.Dtos;

/// <summary>
/// GET /api/v1/knowledge-base/status — what the page may offer. Available: the AI service has the knowledge base.
/// AskEnabled: the company allows sending text to the model. ManageEnabled: the user is a company administrator and the
/// company's AI switch is on (indexing runs on the service's own machine).
/// </summary>
public record KnowledgeBaseStatusDto(bool Available, bool AskEnabled, bool ManageEnabled);

/// <summary>A document in the list. The file's place on disk is never sent.</summary>
public record KnowledgeDocumentDto(
    int Id,
    string Title,
    string FileName,
    long SizeBytes,
    KnowledgeDocumentStatus Status,
    int ChunkCount,
    int CharacterCount,
    bool Truncated,
    UserSummaryDto CreatedBy,
    DateTime CreatedAt,
    DateTime? IndexedAt);

/// <summary>What the controller hands over from the form: the file and the title typed for it (optional).</summary>
public record KnowledgeDocumentUpload(string? FileName, long SizeBytes, Stream Content, string? Title);

public record KnowledgeDocumentFile(Stream Content, string FileName, string ContentType);

public class AskKnowledgeDto
{
    [Required(ErrorMessage = "Soru yazılmalıdır.")]
    [MaxLength(KnowledgeBaseLimits.MaxQuestion, ErrorMessage = "Soru en fazla 2000 karakter olabilir.")]
    public string? Question { get; set; }
}

/// <summary>
/// POST /api/v1/knowledge-base/ask. Found is false when the company's documents do not answer the question; Answer is
/// then null. Nothing is saved.
/// </summary>
public record KnowledgeAnswerDto(
    bool Found,
    string? Answer,
    IReadOnlyList<KnowledgeSourceDto> Sources,
    IReadOnlyList<string> Warnings,
    string ModelName);

/// <summary>A passage the answer used: the document it is from and the passage itself, so the person can check it.</summary>
public record KnowledgeSourceDto(int DocumentId, string Title, string FileName, string Excerpt);

public static class KnowledgeBaseLimits
{
    public const int MaxQuestion = 2000;
}
