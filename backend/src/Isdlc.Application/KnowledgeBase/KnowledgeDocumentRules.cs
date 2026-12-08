using Isdlc.Application.Agents;
using Isdlc.Domain.KnowledgeBase;

namespace Isdlc.Application.KnowledgeBase;

/// <summary>
/// Pure rules for Bilgi Bankası documents: which files are accepted, their default title and where they are kept.
/// No database or disk access. Contract: docs/knowledge-base.md → Kurallar.
/// </summary>
public static class KnowledgeDocumentRules
{
    /// <summary>10 MB: a long Word document with images (the same as the template assistant's files).</summary>
    public const long MaxBytes = 10L * 1024 * 1024;

    /// <summary>About 150 pages; longer text is cut and only its beginning indexed. The AI service's limit too.</summary>
    public const int MaxText = 300_000;

    public const int MaxFileNameLength = 255;

    public const string TooLargeMessage = "Dosya en fazla 10 MB olabilir.";

    public const string EmptyMessage = "Dosya boş.";

    public const string FileNameTooLongMessage = "Dosya adı en fazla 255 karakter olabilir.";

    /// <summary>Accepted extensions (DocumentText reads them) and the content type stored for each.</summary>
    public static readonly IReadOnlyDictionary<string, string> ContentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".txt"] = "text/plain",
        [".md"] = "text/markdown",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    };

    /// <summary>Why the file cannot be added; null when it can. Checked in this order: name, type, emptiness, size.</summary>
    public static string? WhyRejected(string? fileName, long sizeBytes)
    {
        var name = fileName?.Trim() ?? string.Empty;
        if (name.Length > MaxFileNameLength)
        {
            return FileNameTooLongMessage;
        }

        if (ContentTypeFor(name) is null)
        {
            return DocumentText.UnsupportedMessage;
        }

        if (sizeBytes <= 0)
        {
            return EmptyMessage;
        }

        return sizeBytes > MaxBytes ? TooLargeMessage : null;
    }

    /// <summary>The content type for the file's extension, or null when the extension is not accepted.</summary>
    public static string? ContentTypeFor(string? fileName) =>
        Path.GetExtension(fileName ?? string.Empty) is { Length: > 0 } extension
            && ContentTypes.TryGetValue(extension, out var contentType)
            ? contentType
            : null;

    /// <summary>The title the person typed, or the file name without its extension; cut to the column's length.</summary>
    public static string TitleOf(string? title, string fileName)
    {
        var value = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(fileName).Trim() : title.Trim();
        if (value.Length == 0)
        {
            value = fileName.Trim();
        }

        return value.Length > KnowledgeDocument.MaxTitleLength ? value[..KnowledgeDocument.MaxTitleLength] : value;
    }

    /// <summary>
    /// Where the file is kept: "{tenantId}/knowledge/{id}{extension}". The user's file name never enters the path;
    /// only its (accepted) extension is kept.
    /// </summary>
    public static string StorageKey(int tenantId, string fileName, Guid id)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (!ContentTypes.ContainsKey(extension))
        {
            throw new ArgumentException($"Unsupported extension '{extension}'.", nameof(fileName));
        }

        return $"{tenantId}/knowledge/{id:N}{extension}";
    }

    /// <summary>The text as indexed: cut at MaxText. Truncated is true when something was cut.</summary>
    public static (string Text, bool Truncated) Cut(string text) =>
        text.Length > MaxText ? (text[..MaxText], true) : (text, false);
}
