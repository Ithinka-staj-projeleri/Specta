using Isdlc.Application.Agents;

namespace Isdlc.Application.Tests.Agents;

/// <summary>
/// Stands in for the AI service (ai/, Python), so no model is called. The test decides whether it is configured,
/// what it answers or whether it fails, and checks what it was sent.
/// </summary>
public sealed class FakeAgentClient : IAgentClient
{
    public bool IsConfigured { get; init; } = true;
    public bool IsAvailable { get; init; } = true;
    public bool IsTranscriptionAvailable { get; init; } = true;

    public MeetingAgentResult Result { get; init; } = new("Özet", [], 0, "test-model");

    public RiskAgentResult RiskResult { get; init; } = new([], 0, "test-model");

    public RiskAssessmentAgentResult RiskAssessmentResult { get; init; } =
        new(3, 4, "Gerekçe.", "Önleyici aksiyon.", [], "test-model");

    public RequestAgentDraft RequestDraft { get; init; } =
        new("Talep", "Açıklama.", null, [], "test-model");

    public RequestTriageAgentResult Triage { get; set; } = new("ready", null, null, null, "test-model");

    public TemplateAgentDraft TemplateDraft { get; init; } = new("Şablon", null, [], [], [], [], "test-model");

    public MeetingAgentTranscript Transcript { get; init; } = new("Merhaba.\nBaşlayalım.", 61, "tr", false, "test-whisper");

    /// <summary>Thrown instead of answering, like a service that is down.</summary>
    public Exception? Failure { get; init; }

    /// <summary>What the service received; null when it was never called.</summary>
    public MeetingAgentRequest? LastRequest { get; private set; }

    public RiskAgentRequest? LastRiskRequest { get; private set; }

    public RiskAssessmentAgentRequest? LastRiskAssessmentRequest { get; private set; }

    public RequestAgentRequest? LastRequestDraftRequest { get; private set; }

    public TemplateAgentRequest? LastTemplateRequest { get; private set; }

    public RequestTriageAgentRequest? LastTriageRequest { get; private set; }

    /// <summary>The bytes of the last recording sent; null when none was.</summary>
    public byte[]? LastRecording { get; private set; }

    public bool WasCalled =>
        LastRequest is not null || LastRiskRequest is not null || LastRiskAssessmentRequest is not null
        || LastRequestDraftRequest is not null || LastTemplateRequest is not null || LastRecording is not null
        || LastTriageRequest is not null;

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(IsAvailable);

    public Task<bool> IsTranscriptionAvailableAsync(CancellationToken cancellationToken) =>
        Task.FromResult(IsTranscriptionAvailable);

    public Task<MeetingAgentResult> SuggestOpenIssuesAsync(MeetingAgentRequest request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return Answer(Result);
    }

    public Task<RiskAgentResult> SuggestRisksAsync(RiskAgentRequest request, CancellationToken cancellationToken)
    {
        LastRiskRequest = request;
        return Answer(RiskResult);
    }

    public Task<RiskAssessmentAgentResult> AssessRiskAsync(
        RiskAssessmentAgentRequest request, CancellationToken cancellationToken)
    {
        LastRiskAssessmentRequest = request;
        return Answer(RiskAssessmentResult);
    }

    /// <summary>What GET /v1/models answers (Faz 7 · A9).</summary>
    public IReadOnlyList<string> Models { get; init; } = ["gemini-test-flash", "gemini-test-pro"];

    public Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken) => Task.FromResult(Models);

    public Task<RequestAgentDraft> DraftRequestAsync(RequestAgentRequest request, CancellationToken cancellationToken)
    {
        LastRequestDraftRequest = request;
        return Answer(RequestDraft);
    }

    public Task<RequestTriageAgentResult> TriageRequestAsync(
        RequestTriageAgentRequest request, CancellationToken cancellationToken)
    {
        LastTriageRequest = request;
        return Answer(Triage);
    }

    public Task<TemplateAgentDraft> DraftTemplateAsync(TemplateAgentRequest request, CancellationToken cancellationToken)
    {
        LastTemplateRequest = request;
        return Answer(TemplateDraft);
    }

    /// <summary>What the grouping of an .eddx flow answers; by default no milestone and nothing changed.</summary>
    public TemplateGroupResult TemplateGroup { get; set; } = new([], [], [], "test-model");

    public TemplateGroupRequest? LastTemplateGroupRequest { get; private set; }

    public Task<TemplateGroupResult> GroupTemplateAsync(TemplateGroupRequest request, CancellationToken cancellationToken)
    {
        LastTemplateGroupRequest = request;
        return Answer(TemplateGroup);
    }

    public async Task<MeetingAgentTranscript> TranscribeAsync(Stream recording, CancellationToken cancellationToken)
    {
        using var copy = new MemoryStream();
        await recording.CopyToAsync(copy, cancellationToken);
        LastRecording = copy.ToArray();
        return await Answer(Transcript);
    }

    // ---- Bilgi bankası ----

    public bool IsKnowledgeAvailable { get; init; } = true;

    public KnowledgeAgentIndexResult IndexResult { get; init; } = new(3, "test-embedding");

    /// <summary>What the service answers a question; set per test (the sources name the test's own documents).</summary>
    public KnowledgeAgentAnswer KnowledgeAnswer { get; set; } = new(false, null, [], [], "test-model");

    /// <summary>Thrown by the knowledge calls only (index, remove, ask), like an index that is down.</summary>
    public Exception? KnowledgeFailure { get; set; }

    /// <summary>Every document sent to the index, in order.</summary>
    public List<KnowledgeAgentDocument> IndexedDocuments { get; } = [];

    /// <summary>Every (tenant, document) taken out of the index, in order.</summary>
    public List<(int TenantId, int DocumentId)> RemovedDocuments { get; } = [];

    public KnowledgeAgentQuestion? LastKnowledgeQuestion { get; private set; }

    public Task<bool> IsKnowledgeAvailableAsync(CancellationToken cancellationToken) =>
        Task.FromResult(IsKnowledgeAvailable);

    public Task<KnowledgeAgentIndexResult> IndexKnowledgeDocumentAsync(
        KnowledgeAgentDocument document, CancellationToken cancellationToken)
    {
        IndexedDocuments.Add(document);
        return AnswerKnowledge(IndexResult);
    }

    public Task RemoveKnowledgeDocumentAsync(int tenantId, int documentId, CancellationToken cancellationToken)
    {
        RemovedDocuments.Add((tenantId, documentId));
        return AnswerKnowledge(true);
    }

    public Task<KnowledgeAgentAnswer> AskKnowledgeAsync(KnowledgeAgentQuestion question, CancellationToken cancellationToken)
    {
        LastKnowledgeQuestion = question;
        return AnswerKnowledge(KnowledgeAnswer);
    }

    // ---- Mesajlar ----

    /// <summary>What the assistant answers in a conversation; set per test.</summary>
    public ChatAgentReply ChatReply { get; set; } = new("Asistanın cevabı.", [], [], "test-model");

    /// <summary>Every chat request sent, in order.</summary>
    public List<ChatAgentRequest> ChatRequests { get; } = [];

    public Task<ChatAgentReply> ReplyInChatAsync(ChatAgentRequest request, CancellationToken cancellationToken)
    {
        ChatRequests.Add(request);
        return Answer(ChatReply);
    }

    private Task<T> Answer<T>(T result) => Failure is null ? Task.FromResult(result) : Task.FromException<T>(Failure);

    private Task<T> AnswerKnowledge<T>(T result) =>
        KnowledgeFailure is null ? Task.FromResult(result) : Task.FromException<T>(KnowledgeFailure);
}
