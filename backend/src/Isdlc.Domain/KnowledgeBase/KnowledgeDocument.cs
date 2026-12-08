using Isdlc.Domain.Common;
using Isdlc.Domain.Identity;

namespace Isdlc.Domain.KnowledgeBase;

/// <summary>
/// A document in the company's Bilgi Bankası: a .txt, .md or .docx file whose text the AI service has split into passages
/// and indexed, so people can ask questions about it. The file is kept by IFileStorage under <see cref="StorageKey"/>;
/// the search index lives in the AI service (Qdrant) and can be built again from the file. Never deleted: a removed
/// document is marked and taken out of the index. Contract: docs/knowledge-base.md.
/// </summary>
public class KnowledgeDocument : AuditableEntity, ITenantOwned
{
    public const int MaxTitleLength = 200;

    public int Id { get; set; }

    public int TenantId { get; set; }

    /// <summary>Shown in the list and with every answer that uses the document; the file name without its extension by default.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>The name the user gave the file; used as the download name, never as a path.</summary>
    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    /// <summary>Where IFileStorage keeps the file (KnowledgeDocumentRules.StorageKey). Never sent to the browser.</summary>
    public string StorageKey { get; set; } = string.Empty;

    public KnowledgeDocumentStatus Status { get; set; }

    /// <summary>Passages in the index; 0 until the document is indexed.</summary>
    public int ChunkCount { get; set; }

    /// <summary>Characters of text read from the file (after cutting, when <see cref="Truncated"/>).</summary>
    public int CharacterCount { get; set; }

    /// <summary>The text was longer than the index takes and only its beginning was indexed.</summary>
    public bool Truncated { get; set; }

    /// <summary>The embedding model the passages were indexed with; a document indexed with another one must be indexed again.</summary>
    public string? EmbeddingModel { get; set; }

    /// <summary>UTC; the last time the document was indexed successfully.</summary>
    public DateTime? IndexedAt { get; set; }

    /// <summary>Set when the document is removed; a removed document is not listed, searched or downloaded.</summary>
    public DateTime? RemovedAt { get; set; }

    public int? RemovedById { get; set; }

    public User? RemovedBy { get; set; }
}

public enum KnowledgeDocumentStatus
{
    /// <summary>In the index: questions may use it.</summary>
    Indexed,

    /// <summary>Saved, but the AI service could not index it; "Yeniden işle" tries again.</summary>
    Failed,
}
