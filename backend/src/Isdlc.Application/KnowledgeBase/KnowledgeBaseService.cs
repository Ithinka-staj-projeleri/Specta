using Isdlc.Application.Agents;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.KnowledgeBase.Dtos;
using Isdlc.Domain.Agents;
using Isdlc.Domain.KnowledgeBase;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Isdlc.Application.KnowledgeBase;

/// <summary>
/// The company's Bilgi Bankası. Documents are kept here (record and file); their passages are indexed by the AI service
/// (Qdrant, a local embedding model) under the signed-in user's company. Only company administrators add, index again
/// and remove documents; anyone in the company lists, downloads and asks. Contract: docs/knowledge-base.md.
/// </summary>
public class KnowledgeBaseService(
    IApplicationDbContext dbContext,
    IFileStorage fileStorage,
    ICurrentUserService currentUser,
    IAgentClient agents,
    TimeProvider timeProvider,
    ILogger<KnowledgeBaseService>? logger = null) : IKnowledgeBaseService
{
    public const string FileField = "file";

    public const string NoFileMessage = "Dosya seçilmelidir.";

    public const string NotAvailableMessage = "Bilgi bankası bu ortamda açık değil.";

    public const string NotIndexedMessage =
        "Belge kaydedildi ama arama dizinine eklenemedi; listeden \"Yeniden işle\" ile tekrar deneyebilirsiniz.";

    private const string NotFoundMessage = "Belge bulunamadı.";

    /// <summary>The passage shown with an answer; a passage is about 600 characters, so this is only a safety limit.</summary>
    private const int MaxExcerpt = 2000;

    private readonly ILogger _logger = (ILogger?)logger ?? NullLogger.Instance;
    private readonly AgentGate _gate = new(dbContext, currentUser, logger);

    public async Task<KnowledgeBaseStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        var available = await IsAvailableAsync(cancellationToken);
        var company = (await _gate.CompanyAiAsync(cancellationToken)).Switches;
        return new KnowledgeBaseStatusDto(
            available,
            available && CompanyAiRules.MaySendText(company),
            available && CompanyAiRules.MayTranscribe(company) && currentUser.IsTenantAdmin);
    }

    public async Task<PagedResult<KnowledgeDocumentDto>> ListAsync(
        PageRequest pageRequest, CancellationToken cancellationToken)
    {
        EnsureSignedIn();

        var query = dbContext.KnowledgeDocuments.AsNoTracking().Where(x => x.RemovedAt == null);
        var total = await query.CountAsync(cancellationToken);
        var items = await ToDto(query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).ApplyPaging(pageRequest))
            .ToListAsync(cancellationToken);
        return new PagedResult<KnowledgeDocumentDto>(items, total);
    }

    public async Task<KnowledgeDocumentDto> UploadAsync(KnowledgeDocumentUpload? upload, CancellationToken cancellationToken)
    {
        var tenantId = EnsureTenantAdmin();
        await EnsureIndexingAllowedAsync(cancellationToken);

        if (upload is null)
        {
            throw FieldError(NoFileMessage);
        }

        var fileName = NameOnly(upload.FileName);
        if (KnowledgeDocumentRules.WhyRejected(fileName, upload.SizeBytes) is { } reason)
        {
            throw FieldError(reason);
        }

        // Read into memory once (at most 10 MB): a .docx is read as a zip, which needs a stream it can seek in, and
        // DocumentText closes the stream it reads, so the file is saved from its own copy.
        var content = await ReadAllAsync(upload.Content, cancellationToken);
        var (text, truncated) = KnowledgeDocumentRules.Cut(DocumentText.Read(new MemoryStream(content), fileName));

        // The file is written first: if saving the record then fails, an unused file is left under a key that is never
        // reused, while the opposite order could leave a record without its file.
        var key = KnowledgeDocumentRules.StorageKey(tenantId, fileName, Guid.NewGuid());
        using (var file = new MemoryStream(content))
        {
            await fileStorage.SaveAsync(file, key, cancellationToken);
        }

        // Saved as not indexed until the service says it is, so a failure leaves a record that can be indexed again.
        var document = new KnowledgeDocument
        {
            Title = KnowledgeDocumentRules.TitleOf(upload.Title, fileName),
            FileName = fileName,
            ContentType = KnowledgeDocumentRules.ContentTypeFor(fileName)!,
            SizeBytes = upload.SizeBytes,
            StorageKey = key,
            Status = KnowledgeDocumentStatus.Failed,
            CharacterCount = text.Length,
            Truncated = truncated,
        };
        dbContext.KnowledgeDocuments.Add(document);
        await dbContext.SaveChangesAsync(cancellationToken);

        await IndexAsync(document, tenantId, text, cancellationToken);
        return await GetDtoAsync(document.Id, cancellationToken);
    }

    public async Task<KnowledgeDocumentDto> ReindexAsync(int id, CancellationToken cancellationToken)
    {
        var tenantId = EnsureTenantAdmin();
        await EnsureIndexingAllowedAsync(cancellationToken);

        var document = await dbContext.KnowledgeDocuments
            .SingleOrDefaultAsync(x => x.Id == id && x.RemovedAt == null, cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);

        byte[] content;
        await using (var file = await fileStorage.OpenReadAsync(document.StorageKey, cancellationToken)
            ?? throw new NotFoundException("Dosya bulunamadı."))
        {
            content = await ReadAllAsync(file, cancellationToken);
        }

        var (text, truncated) = KnowledgeDocumentRules.Cut(DocumentText.Read(new MemoryStream(content), document.FileName));
        document.CharacterCount = text.Length;
        document.Truncated = truncated;

        await IndexAsync(document, tenantId, text, cancellationToken);
        return await GetDtoAsync(document.Id, cancellationToken);
    }

    public async Task RemoveAsync(int id, CancellationToken cancellationToken)
    {
        var tenantId = EnsureTenantAdmin();

        var document = await dbContext.KnowledgeDocuments
            .SingleOrDefaultAsync(x => x.Id == id && x.RemovedAt == null, cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);

        // Removing must work even when the AI service is off: the record is marked either way, and AskAsync never shows
        // a removed document's passage. Its passages are then left in the index until it is reachable again.
        if (agents.IsConfigured)
        {
            try
            {
                await agents.RemoveKnowledgeDocumentAsync(tenantId, document.Id, cancellationToken);
            }
            catch (ServiceUnavailableException error)
            {
                _logger.LogWarning(error, "Knowledge document {DocumentId} was not taken out of the index", document.Id);
            }
        }

        document.RemovedAt = timeProvider.GetUtcNow().UtcDateTime;
        document.RemovedById = currentUser.UserId;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<KnowledgeDocumentFile> OpenAsync(int id, CancellationToken cancellationToken)
    {
        EnsureSignedIn();

        // The company filter applies here: another company's document is not found.
        var document = await dbContext.KnowledgeDocuments
            .AsNoTracking()
            .Where(x => x.Id == id && x.RemovedAt == null)
            .Select(x => new { x.FileName, x.ContentType, x.StorageKey })
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(NotFoundMessage);

        var content = await fileStorage.OpenReadAsync(document.StorageKey, cancellationToken)
            ?? throw new NotFoundException("Dosya bulunamadı.");
        return new KnowledgeDocumentFile(content, document.FileName, document.ContentType);
    }

    public async Task<KnowledgeAnswerDto> AskAsync(AskKnowledgeDto request, CancellationToken cancellationToken)
    {
        var tenantId = EnsureSignedIn();
        if (!await IsAvailableAsync(cancellationToken))
        {
            throw new ServiceUnavailableException(NotAvailableMessage);
        }

        // The passages found are sent to the company's text model: the same switches and limit as the other assistants.
        var model = await _gate.EnsureCompanyAllowsAsync(sendsText: true, cancellationToken);

        // [Required] on the DTO guarantees the question.
        var result = await _gate.TrackAsync(
            AiAssistant.KnowledgeAnswer, null, model,
            () => agents.AskKnowledgeAsync(new KnowledgeAgentQuestion(tenantId, request.Question!.Trim(), model), cancellationToken),
            r => r.Usage,
            cancellationToken);

        // Only the company's documents that are still listed (the query filter and RemovedAt): a passage of a removed
        // document left in the index is never shown.
        var ids = result.Sources.Select(s => s.DocumentId).Distinct().ToList();
        var documents = await dbContext.KnowledgeDocuments
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id) && x.RemovedAt == null)
            .Select(x => new { x.Id, x.Title, x.FileName })
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var sources = result.Sources
            .Where(s => documents.ContainsKey(s.DocumentId))
            .Select(s => new KnowledgeSourceDto(
                s.DocumentId,
                documents[s.DocumentId].Title,
                documents[s.DocumentId].FileName,
                s.Text.Length > MaxExcerpt ? s.Text[..MaxExcerpt] : s.Text))
            .ToList();

        // An answer that rested only on documents no longer listed is not shown.
        var found = result.Found && result.Answer is not null && (sources.Count > 0 || result.Sources.Count == 0);
        return found
            ? new KnowledgeAnswerDto(true, result.Answer, sources, result.Warnings, result.ModelName)
            : new KnowledgeAnswerDto(false, null, [], [], result.ModelName);
    }

    /// <summary>
    /// Indexes the text and records the result on the document, which is saved either way. A failure keeps the document
    /// (status Failed) and tells the person it can be indexed again.
    /// </summary>
    private async Task IndexAsync(KnowledgeDocument document, int tenantId, string text, CancellationToken cancellationToken)
    {
        try
        {
            var indexed = await _gate.TrackAsync(
                AiAssistant.KnowledgeIndex, null, null,
                () => agents.IndexKnowledgeDocumentAsync(
                    new KnowledgeAgentDocument(tenantId, document.Id, document.Title, text), cancellationToken),
                r => new AgentUsage(r.EmbeddingModel, null, null, null),
                cancellationToken);

            document.Status = KnowledgeDocumentStatus.Indexed;
            document.ChunkCount = indexed.ChunkCount;
            document.EmbeddingModel = Cut(indexed.EmbeddingModel, 100);
            document.IndexedAt = timeProvider.GetUtcNow().UtcDateTime;
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (ServiceUnavailableException error)
        {
            document.Status = KnowledgeDocumentStatus.Failed;
            await dbContext.SaveChangesAsync(CancellationToken.None);
            throw new ServiceUnavailableException($"{error.Message} {NotIndexedMessage}");
        }
    }

    private async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        agents.IsConfigured && await agents.IsKnowledgeAvailableAsync(cancellationToken);

    /// <summary>Indexing runs on the AI service's own machine: it needs the company's AI switch, not its data sharing.</summary>
    private async Task EnsureIndexingAllowedAsync(CancellationToken cancellationToken)
    {
        if (!await IsAvailableAsync(cancellationToken))
        {
            throw new ServiceUnavailableException(NotAvailableMessage);
        }

        await _gate.EnsureCompanyAllowsAsync(sendsText: false, cancellationToken);
    }

    private int EnsureSignedIn() =>
        currentUser.UserId is not null && currentUser.TenantId is { } tenantId
            ? tenantId
            : throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");

    private int EnsureTenantAdmin() =>
        currentUser.UserId is not null && currentUser.IsTenantAdmin && currentUser.TenantId is { } tenantId
            ? tenantId
            : throw new ForbiddenException(Tenants.TenantSettingsService.TenantAdminRequired);

    private async Task<KnowledgeDocumentDto> GetDtoAsync(int id, CancellationToken cancellationToken) =>
        await ToDto(dbContext.KnowledgeDocuments.AsNoTracking().Where(x => x.Id == id)).SingleAsync(cancellationToken);

    private IQueryable<KnowledgeDocumentDto> ToDto(IQueryable<KnowledgeDocument> query) =>
        query.Select(x => new KnowledgeDocumentDto(
            x.Id,
            x.Title,
            x.FileName,
            x.SizeBytes,
            x.Status,
            x.ChunkCount,
            x.CharacterCount,
            x.Truncated,
            dbContext.Users.Where(u => u.Id == x.CreatedById).Select(u => new UserSummaryDto(u.Id, u.FullName)).First(),
            x.CreatedAt,
            x.IndexedAt));

    /// <summary>Only the file's own name: some browsers send the full path.</summary>
    private static string NameOnly(string? fileName) => (fileName ?? string.Empty).Split('/', '\\').Last().Trim();

    private static string Cut(string value, int limit) => value.Length > limit ? value[..limit] : value;

    private static async Task<byte[]> ReadAllAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, cancellationToken);
        return copy.ToArray();
    }

    private static FieldValidationException FieldError(string message) =>
        new(new Dictionary<string, string[]> { [FileField] = [message] });
}
