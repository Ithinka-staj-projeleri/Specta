using Isdlc.Application.Agents.Dtos;

namespace Isdlc.Application.Agents;

/// <summary>
/// AI assistants. They prepare suggestions; a person reviews them and saves through the normal screens.
/// Design: docs/ai-vision.md. Contracts: docs/open-issues-meetings-api.md and docs/risks-api.md → "Yapay zekâ önerileri".
/// </summary>
public interface IAgentService
{
    /// <summary>The screens show an AI button only when the service is configured and answering.</summary>
    Task<AgentStatusDto> GetStatusAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Decisions, actions and other open issues found in meeting notes, for the new minutes form.
    /// 404 project missing, 409 project not active, 503 the AI service is off or not reachable.
    /// </summary>
    Task<MeetingSuggestionsDto> SuggestMeetingItemsAsync(
        int projectId, SuggestMeetingItemsDto request, CancellationToken cancellationToken);

    /// <summary>
    /// Risks found in a text, each with a suggested category, probability, impact and preventive action.
    /// 404 project missing, 409 project not active, 503 the AI service is off or not reachable.
    /// </summary>
    Task<RiskSuggestionsDto> SuggestRisksAsync(int projectId, SuggestRisksDto request, CancellationToken cancellationToken);

    /// <summary>
    /// Suggested probability, impact and preventive action for the risk a person is typing in the form.
    /// Same errors as SuggestRisksAsync.
    /// </summary>
    Task<RiskAssessmentSuggestionDto> SuggestRiskAssessmentAsync(
        int projectId, SuggestRiskAssessmentDto request, CancellationToken cancellationToken);

    /// <summary>
    /// The new request form filled from the e-mail a request came with; nothing is saved.
    /// 403 when the user may not open a request (it needs Analysis), 503 the AI service is off or not reachable.
    /// </summary>
    Task<RequestDraftDto> DraftRequestFromEmailAsync(DraftRequestFromEmailDto request, CancellationToken cancellationToken);

    /// <summary>
    /// A project template (milestones, work items, links) drafted from a company's process text; nothing is saved.
    /// 403 when the user is not a company administrator, 503 the AI service is off or not reachable.
    /// </summary>
    Task<TemplateDraftDto> DraftTemplateAsync(DraftTemplateDto request, CancellationToken cancellationToken);

    /// <summary>
    /// The text of an uploaded .txt, .md or .docx file, for the template assistant; nothing is saved or sent out.
    /// 403 when the user is not a company administrator, 400 no file, too large, unsupported or unreadable.
    /// </summary>
    Task<DocumentTextDto> ReadDocumentTextAsync(Stream? file, string? fileName, long length, CancellationToken cancellationToken);

    /// <summary>
    /// A meeting recording as text, made on the AI service's machine (the audio is not sent to a model provider).
    /// 404 project missing, 409 project not active, 400 no file or not audio, 503 the AI service is off or not reachable.
    /// </summary>
    Task<MeetingTranscriptDto> TranscribeMeetingAsync(
        int projectId, Stream? recording, long length, CancellationToken cancellationToken);
}
