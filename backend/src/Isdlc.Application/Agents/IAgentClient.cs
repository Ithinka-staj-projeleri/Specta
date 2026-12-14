namespace Isdlc.Application.Agents;

/// <summary>
/// The agents of the AI service (ai/, Python). Implemented in Infrastructure over HTTP.
/// The agents only suggest; nothing is saved by them.
/// </summary>
public interface IAgentClient
{
    /// <summary>False when no service address is configured: the feature is off.</summary>
    bool IsConfigured { get; }

    /// <summary>Configured, running and has a model (GET /health). Cached briefly; never throws.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>The service has speech to text installed (GET /health). Cached with IsAvailableAsync; never throws.</summary>
    Task<bool> IsTranscriptionAvailableAsync(CancellationToken cancellationToken);

    /// <summary>Open issue suggestions from meeting notes. ServiceUnavailableException (503) when the service fails.</summary>
    Task<MeetingAgentResult> SuggestOpenIssuesAsync(MeetingAgentRequest request, CancellationToken cancellationToken);

    /// <summary>Risks found in a text, scored and with a preventive action. 503 when the service fails.</summary>
    Task<RiskAgentResult> SuggestRisksAsync(RiskAgentRequest request, CancellationToken cancellationToken);

    /// <summary>Probability, impact and preventive action for one risk a person typed. 503 when the service fails.</summary>
    Task<RiskAssessmentAgentResult> AssessRiskAsync(
        RiskAssessmentAgentRequest request, CancellationToken cancellationToken);

    /// <summary>The request form filled from the e-mail a request came with. 503 when the service fails.</summary>
    Task<RequestAgentDraft> DraftRequestAsync(RequestAgentRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// The first look at a new request: ready, one thing missing or a duplicate of one of the others. 503 when the service
    /// fails.
    /// </summary>
    Task<RequestTriageAgentResult> TriageRequestAsync(RequestTriageAgentRequest request, CancellationToken cancellationToken);

    /// <summary>A project template draft from a company's process text. 503 when the service fails.</summary>
    Task<TemplateAgentDraft> DraftTemplateAsync(TemplateAgentRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Milestones for a flow's work items, read from an .eddx diagram, and which of them need approval. The items, their
    /// order and links stay as they are. 503 when the service fails.
    /// </summary>
    Task<TemplateGroupResult> GroupTemplateAsync(TemplateGroupRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// A meeting recording as text, made on the AI service's machine. BusinessRuleException (400) when the file is not
    /// audio or too large; 503 when the service fails or does not answer in 30 minutes.
    /// </summary>
    Task<MeetingAgentTranscript> TranscribeAsync(Stream recording, CancellationToken cancellationToken);

    /// <summary>The text models the service can use (GET /v1/models); empty when the service is off or fails. Never throws.</summary>
    Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken);

    /// <summary>The service has the knowledge base's index and embedding model (GET /health). Cached; never throws.</summary>
    Task<bool> IsKnowledgeAvailableAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Splits the document's text into passages and indexes them under the company, replacing what was indexed before.
    /// 503 when the service or its index fails.
    /// </summary>
    Task<KnowledgeAgentIndexResult> IndexKnowledgeDocumentAsync(
        KnowledgeAgentDocument document, CancellationToken cancellationToken);

    /// <summary>Takes the document's passages out of the index. 503 when the service or its index fails.</summary>
    Task RemoveKnowledgeDocumentAsync(int tenantId, int documentId, CancellationToken cancellationToken);

    /// <summary>An answer from the company's indexed passages, with the passages it used. 503 when the service fails.</summary>
    Task<KnowledgeAgentAnswer> AskKnowledgeAsync(KnowledgeAgentQuestion question, CancellationToken cancellationToken);

    /// <summary>
    /// The assistant's answer in a Mesajlar conversation, from the messages, the project and (when asked) the company's
    /// Bilgi Bankası passages. 503 when the service fails.
    /// </summary>
    Task<ChatAgentReply> ReplyInChatAsync(ChatAgentRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// What the chat assistant gets: the latest messages (oldest first), the project as text (null when the conversation has
/// none) and whether to look in the company's Bilgi Bankası. TenantId is always the signed-in user's company.
/// </summary>
public record ChatAgentRequest(
    int TenantId,
    IReadOnlyList<ChatAgentMessage> Messages,
    string? ProjectContext,
    bool UseKnowledge,
    string? Model = null);

/// <summary>One message as the assistant reads it: who wrote it (a person's name, or the assistant) and the text.</summary>
public record ChatAgentMessage(string Author, bool IsAssistant, string Text);

/// <summary>The answer and the Bilgi Bankası passages it used (empty when it used none).</summary>
public record ChatAgentReply(
    string Answer,
    IReadOnlyList<KnowledgeAgentSource> Sources,
    IReadOnlyList<string> Warnings,
    string ModelName,
    AgentUsage? Usage = null);

/// <summary>A document's text for the index; TenantId is always the signed-in user's company.</summary>
public record KnowledgeAgentDocument(int TenantId, int DocumentId, string Title, string Text);

public record KnowledgeAgentIndexResult(int ChunkCount, string EmbeddingModel);

public record KnowledgeAgentQuestion(int TenantId, string Question, string? Model = null);

/// <summary>Found is false when the documents do not answer the question; Answer is then null and Sources empty.</summary>
public record KnowledgeAgentAnswer(
    bool Found,
    string? Answer,
    IReadOnlyList<KnowledgeAgentSource> Sources,
    IReadOnlyList<string> Warnings,
    string ModelName,
    AgentUsage? Usage = null);

/// <summary>One passage an answer used: its document, its place in the document and its text.</summary>
public record KnowledgeAgentSource(int DocumentId, int ChunkIndex, string Text, double Score);

/// <summary>What the agent gets: only the project code, the date, the current step and the notes.</summary>
public record MeetingAgentRequest(
    string ProjectCode, DateOnly MeetingDate, string Notes, string? CurrentStep, string? Model = null);

/// <summary>Minutes is null when the agent could not draft them; the open issues are still usable.</summary>
public record MeetingAgentResult(
    string Summary,
    IReadOnlyList<MeetingAgentItem> Items,
    int InvalidCount,
    string ModelName,
    MeetingAgentMinutes? Minutes = null,
    AgentUsage? Usage = null);

/// <summary>
/// The minutes' info as the agent drafts it. Type is a MeetingType name; agenda and next steps have one "- " line each.
/// A participant's role is there only when the notes give it.
/// </summary>
public record MeetingAgentMinutes(
    string Type,
    string? TypeReason,
    IReadOnlyList<MeetingAgentParticipant> Participants,
    string Agenda,
    string? Summary,
    string? NextSteps,
    IReadOnlyList<string> Warnings);

public record MeetingAgentParticipant(string Name, string? Role);

/// <summary>One suggestion as the agent returns it. Type is an OpenIssueType name ("Action", "Decision", ...).</summary>
public record MeetingAgentItem(
    string Type,
    string Title,
    string? Description,
    string? OwnerName,
    DateOnly? DueDate,
    string Evidence,
    IReadOnlyList<string> Warnings);

/// <summary>
/// What the risk agent gets: only the project code, the current step, the text and the names of the company's active
/// risk categories (the agent picks one of them, or none when the list is empty).
/// </summary>
public record RiskAgentRequest(
    string ProjectCode, string SourceText, string? CurrentStep, IReadOnlyList<string> Categories, string? Model = null);

public record RiskAgentResult(
    IReadOnlyList<RiskAgentItem> Items, int InvalidCount, string ModelName, AgentUsage? Usage = null);

/// <summary>
/// One risk as the agent returns it. Category is one of the category names sent, or null; probability and impact are null
/// when the model did not score the risk (the warnings say why).
/// </summary>
public record RiskAgentItem(
    string Title,
    string? Description,
    string? Category,
    int? Probability,
    int? Impact,
    string? AssessmentReason,
    string? Mitigation,
    string? Evidence,
    IReadOnlyList<string> Warnings);

/// <summary>One risk a person is typing: only its title and description, the project code and the current step.</summary>
public record RiskAssessmentAgentRequest(
    string ProjectCode, string Title, string? Description, string? CurrentStep, string? Model = null);

public record RiskAssessmentAgentResult(
    int? Probability,
    int? Impact,
    string? AssessmentReason,
    string? Mitigation,
    IReadOnlyList<string> Warnings,
    string ModelName,
    AgentUsage? Usage = null);

/// <summary>What the request agent gets: only the e-mail and today's date (for "yıl sonuna kadar" style dates).</summary>
public record RequestAgentRequest(string EmailText, DateOnly Today, string? Model = null);

/// <summary>
/// The request form as the agent fills it; a field is null when the e-mail does not say it.
/// </summary>
public record RequestAgentDraft(
    string? Name,
    string? Description,
    DateOnly? DueDate,
    IReadOnlyList<string> Warnings,
    string ModelName,
    AgentUsage? Usage = null,
    string? Type = null, // Tür as the service names it: Bug, Discussion, Feature
    string? Priority = null); // Öncelik: Low, Medium, High, Urgent

/// <summary>
/// What the triage agent gets: the new request and the company's other open requests (code, name, a short description,
/// status). Type and status are enum names.
/// </summary>
public record RequestTriageAgentRequest(
    RequestTriageAgentItem Request, IReadOnlyList<RequestTriageAgentOther> Others, string? Model = null);

public record RequestTriageAgentItem(
    string Code, string Name, string Description, string Type, string? Priority, DateOnly? DueDate);

public record RequestTriageAgentOther(string Code, string Name, string Description, string Status);

/// <summary>
/// Outcome: ready, missing_info or duplicate. SuggestedType a RequestType name other than the request's; DuplicateOf the
/// code of one of the others. Message null: nothing needs saying.
/// </summary>
public record RequestTriageAgentResult(
    string Outcome,
    string? SuggestedType,
    string? DuplicateOf,
    string? Message,
    string ModelName,
    AgentUsage? Usage = null);

/// <summary>What the template agent gets: only the process text.</summary>
public record TemplateAgentRequest(string SourceText, string? Model = null);

/// <summary>
/// A project template as the agent drafts it, in the template's shape: keys valid only inside the draft (m1, w1...),
/// Priority a WorkItemPriority name. Checked again by the backend before it reaches the editor.
/// </summary>
public record TemplateAgentDraft(
    string? Name,
    string? Description,
    IReadOnlyList<TemplateAgentMilestone> Milestones,
    IReadOnlyList<TemplateAgentWorkItem> WorkItems,
    IReadOnlyList<TemplateAgentLink> Links,
    IReadOnlyList<string> Warnings,
    string ModelName,
    AgentUsage? Usage = null);

public record TemplateAgentMilestone(string Key, string Name, string? Description);

public record TemplateAgentWorkItem(
    string Key, string? MilestoneKey, string Title, string? Description, string? Priority, bool RequiresApproval);

/// <summary>The item with WorkItemKey waits for the one with WaitsForKey.</summary>
public record TemplateAgentLink(string WorkItemKey, string WaitsForKey);

/// <summary>What the grouping gets: the flow's name and its work items in order (only titles; no people, no dates).</summary>
public record TemplateGroupRequest(string FlowName, IReadOnlyList<TemplateGroupItem> Items, string? Model = null);

public record TemplateGroupItem(string Key, string Title, bool IsDecision);

/// <summary>Milestones in order and each item's milestone (null: none) and approval; items not named keep theirs.</summary>
public record TemplateGroupResult(
    IReadOnlyList<TemplateAgentMilestone> Milestones,
    IReadOnlyList<TemplateGroupAssignment> Assignments,
    IReadOnlyList<string> Warnings,
    string ModelName,
    AgentUsage? Usage = null);

public record TemplateGroupAssignment(string WorkItemKey, string? MilestoneKey, bool RequiresApproval);

/// <summary>A recording as text: one segment per line; Truncated when it was cut to the notes limit.</summary>
public record MeetingAgentTranscript(
    string Text, int DurationSeconds, string Language, bool Truncated, string ModelName, AgentUsage? Usage = null);

/// <summary>
/// What one request used (Faz 7 · A9), as the service reports it: the model that answered, tokens for text, seconds for a
/// recording. Written to AiUsage.
/// </summary>
public record AgentUsage(string Model, int? InputTokens, int? OutputTokens, int? AudioSeconds);
