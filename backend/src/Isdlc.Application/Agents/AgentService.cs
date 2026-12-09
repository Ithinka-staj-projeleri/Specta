using Isdlc.Application.Agents.Dtos;
using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;
using Isdlc.Application.Meetings.Dtos;
using Isdlc.Application.OpenIssues;
using Isdlc.Application.Risks;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Meetings;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Risks;
using Isdlc.Domain.Agents;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Isdlc.Application.Agents;

public class AgentService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    IAgentClient agents,
    ILogger<AgentService>? logger = null) : IAgentService
{
    private readonly AgentGate _gate = new(dbContext, currentUser, logger);

    public async Task<AgentStatusDto> GetStatusAsync(CancellationToken cancellationToken)
    {
        var available = await agents.IsAvailableAsync(cancellationToken);
        var company = (await _gate.CompanyAiAsync(cancellationToken)).Switches;

        // The company's switches come on top of the service (docs/multi-tenancy.md → Yapay zekâ ayarlarının etkisi).
        var sendsText = available && CompanyAiRules.MaySendText(company);
        var transcription = available && CompanyAiRules.MayTranscribe(company)
            && await agents.IsTranscriptionAvailableAsync(cancellationToken);
        return new AgentStatusDto(sendsText, sendsText, sendsText, transcription, sendsText);
    }

    public async Task<MeetingTranscriptDto> TranscribeMeetingAsync(
        int projectId, Stream? recording, long length, CancellationToken cancellationToken)
    {
        // Same checks as the minutes suggestions (signed in, project active, service configured), but the recording
        // stays on the AI service's machine: the company's permission to send data out is not needed.
        await PrepareAsync(projectId, cancellationToken, sendsText: false);

        if (recording is null || length == 0)
        {
            throw new BusinessRuleException("Kayıt dosyası seçilmelidir.");
        }

        // Speech to text runs on the service's own model (Whisper): the company's text model is not sent.
        var transcript = await _gate.TrackAsync(
            AiAssistant.Transcription, projectId, null,
            () => agents.TranscribeAsync(recording, cancellationToken),
            t => t.Usage ?? new AgentUsage(t.ModelName, null, null, t.DurationSeconds),
            cancellationToken);
        return new MeetingTranscriptDto(transcript.Text, transcript.DurationSeconds, transcript.Language, transcript.Truncated);
    }

    public async Task<MeetingSuggestionsDto> SuggestMeetingItemsAsync(
        int projectId, SuggestMeetingItemsDto request, CancellationToken cancellationToken)
    {
        // The current step tells the agent what kind of meeting this probably was (e.g. 7.1 analysis meetings).
        var (project, currentStep, model) = await PrepareAsync(projectId, cancellationToken);

        // [Required] on the DTO guarantees these values.
        var result = await _gate.TrackAsync(
            AiAssistant.MeetingSuggestions, projectId, model,
            () => agents.SuggestOpenIssuesAsync(
                new MeetingAgentRequest(project.Code, request.MeetingDate!.Value, request.Notes!.Trim(), currentStep, model),
                cancellationToken),
            r => r.Usage,
            cancellationToken);

        var users = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.IsActive)
            .Select(u => new ActionOwners.User(u.Id, u.FullName))
            .ToListAsync(cancellationToken);
        var participants = result.Minutes?.Participants.Select(p => p.Name.Trim()).Where(n => n.Length > 0).ToList() ?? [];

        var decisions = new List<SuggestedDecisionDto>();
        var actions = new List<SuggestedActionDto>();
        var others = new List<SuggestedOpenIssueDto>();
        var skipped = result.InvalidCount;

        foreach (var item in result.Items)
        {
            if (!Enum.TryParse<OpenIssueType>(item.Type, out var type) || string.IsNullOrWhiteSpace(item.Title))
            {
                skipped++;
                continue;
            }

            var title = item.Title.Trim();
            switch (type)
            {
                case OpenIssueType.Decision:
                    // A decision is saved owned by whoever saves the minutes, so the agent's owner is not used.
                    decisions.Add(new SuggestedDecisionDto(title, item.Evidence));
                    break;

                case OpenIssueType.Action:
                    var owner = ActionOwners.Resolve(OpenIssueRules.Clean(item.OwnerName), users, participants);
                    actions.Add(new SuggestedActionDto(
                        title,
                        owner.UserId,
                        owner.Name,
                        item.DueDate,
                        item.Evidence,
                        owner.Warning is null ? item.Warnings : [.. item.Warnings, owner.Warning]));
                    break;

                default:
                    others.Add(new SuggestedOpenIssueDto(type, title, OpenIssueRules.Clean(item.OwnerName), item.DueDate, item.Evidence));
                    break;
            }
        }

        return new MeetingSuggestionsDto(
            result.Summary, decisions, actions, others, skipped, result.ModelName, MinutesDraftOf(result.Minutes));
    }

    /// <summary>
    /// The minutes' info only when it would pass the minutes form's own rules (known type, 1–30 participants with
    /// names up to 100 characters, an agenda up to 4000); otherwise the person fills it in as before.
    /// A role, summary or next steps over its limit is dropped on its own: the rest of the draft is still useful.
    /// </summary>
    private static MinutesDraftDto? MinutesDraftOf(MeetingAgentMinutes? minutes)
    {
        if (minutes is null || !Enum.TryParse<MeetingType>(minutes.Type, out var type) || !Enum.IsDefined(type))
        {
            return null;
        }

        var participants = minutes.Participants
            .Select(p => (Name: p.Name.Trim(), Role: OpenIssueRules.Clean(p.Role)))
            .Where(p => p.Name.Length > 0)
            .ToList();
        var agenda = minutes.Agenda.Trim();
        if (participants.Count is 0 or > MeetingParticipant.MaxCount
            || participants.Any(p => p.Name.Length > MeetingParticipant.MaxNameLength)
            || agenda.Length is 0 or > Meeting.MaxAgendaLength)
        {
            return null;
        }

        return new MinutesDraftDto(
            type,
            OpenIssueRules.Clean(minutes.TypeReason),
            participants
                .Select(p => new MeetingParticipantDto
                {
                    Name = p.Name,
                    Role = p.Role is { Length: <= MeetingParticipant.MaxRoleLength } ? p.Role : null,
                })
                .ToList(),
            agenda,
            WithinLimit(minutes.Summary, Meeting.MaxSummaryLength),
            WithinLimit(minutes.NextSteps, Meeting.MaxNextStepsLength),
            minutes.Warnings);
    }

    /// <summary>Trimmed text, or null when it is empty or longer than the form accepts.</summary>
    private static string? WithinLimit(string? text, int limit) =>
        OpenIssueRules.Clean(text) is { } value && value.Length <= limit ? value : null;

    public async Task<RiskSuggestionsDto> SuggestRisksAsync(
        int projectId, SuggestRisksDto request, CancellationToken cancellationToken)
    {
        var (project, currentStep, model) = await PrepareAsync(projectId, cancellationToken);

        // The agent picks one of the company's own categories; it answers with the name.
        var categories = await dbContext.RiskCategories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync(cancellationToken);

        // [Required] on the DTO guarantees the value.
        var result = await _gate.TrackAsync(
            AiAssistant.RiskSuggestions, projectId, model,
            () => agents.SuggestRisksAsync(
                new RiskAgentRequest(
                    project.Code, request.SourceText!.Trim(), currentStep, categories.Select(c => c.Name).ToList(), model),
                cancellationToken),
            r => r.Usage,
            cancellationToken);

        var items = new List<SuggestedRiskDto>();
        var skipped = result.InvalidCount;
        foreach (var item in result.Items)
        {
            var title = item.Title.Trim();
            if (title.Length is 0 or > 300)
            {
                skipped++;
                continue;
            }

            var warnings = item.Warnings.ToList();
            var (probability, impact) = CheckScore(item.Probability, item.Impact, warnings);
            var category = categories.FirstOrDefault(
                c => string.Equals(c.Name, item.Category?.Trim(), StringComparison.OrdinalIgnoreCase));
            items.Add(new SuggestedRiskDto(
                title,
                OpenIssueRules.Clean(item.Description),
                category?.Id,
                category?.Name,
                probability,
                impact,
                ScoreOf(probability, impact),
                SeverityOf(probability, impact),
                OpenIssueRules.Clean(item.AssessmentReason),
                OpenIssueRules.Clean(item.Mitigation),
                OpenIssueRules.Clean(item.Evidence),
                warnings));
        }

        return new RiskSuggestionsDto(items, skipped, result.ModelName);
    }

    public async Task<RiskAssessmentSuggestionDto> SuggestRiskAssessmentAsync(
        int projectId, SuggestRiskAssessmentDto request, CancellationToken cancellationToken)
    {
        var (project, currentStep, model) = await PrepareAsync(projectId, cancellationToken);

        // [Required] on the DTO guarantees the title.
        var result = await _gate.TrackAsync(
            AiAssistant.RiskAssessment, projectId, model,
            () => agents.AssessRiskAsync(
                new RiskAssessmentAgentRequest(
                    project.Code, request.Title!.Trim(), OpenIssueRules.Clean(request.Description), currentStep, model),
                cancellationToken),
            r => r.Usage,
            cancellationToken);

        var warnings = result.Warnings.ToList();
        var (probability, impact) = CheckScore(result.Probability, result.Impact, warnings);
        return new RiskAssessmentSuggestionDto(
            probability,
            impact,
            ScoreOf(probability, impact),
            SeverityOf(probability, impact),
            OpenIssueRules.Clean(result.AssessmentReason),
            OpenIssueRules.Clean(result.Mitigation),
            warnings,
            result.ModelName);
    }

    /// <summary>
    /// Checks shared by every suggestion: signed in, the project exists and is active (suggestions are only useful
    /// where the records can be saved), the service is configured. Returns the project and its current step.
    /// </summary>
    public async Task<RequestDraftDto> DraftRequestFromEmailAsync(
        DraftRequestFromEmailDto request, CancellationToken cancellationToken)
    {
        // Only who may open a request may have one drafted (the same rule as ProjectService.CreateAsync).
        var userId = currentUser.UserId
            ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");
        if (!await dbContext.IsActiveUserWithAsync(userId, Permission.Analysis, cancellationToken))
        {
            throw new ForbiddenException(
                PermissionMessages.ForNewRequest(await dbContext.TenantAdminNamesAsync(cancellationToken)));
        }

        if (!agents.IsConfigured)
        {
            throw new ServiceUnavailableException("Yapay zekâ servisi bu ortamda açık değil.");
        }

        var model = await _gate.EnsureCompanyAllowsAsync(sendsText: true, cancellationToken);

        // [Required] on the DTO guarantees the text.
        var draft = await _gate.TrackAsync(
            AiAssistant.RequestDraft, null, model,
            () => agents.DraftRequestAsync(
                new RequestAgentRequest(request.EmailText!.Trim(), DateOnly.FromDateTime(DateTime.UtcNow), model),
                cancellationToken),
            d => d.Usage,
            cancellationToken);

        // The agent checks the same limits; checked again here so a suggestion never breaks the form.
        return new RequestDraftDto(
            WithinLimit(draft.Name, RequestDraftLimits.Short),
            WithinLimit(draft.Description, RequestDraftLimits.Long),
            Choice<RequestType>(draft.Type),
            Choice<ProjectPriority>(draft.Priority),
            draft.DueDate,
            draft.Warnings,
            draft.ModelName);
    }

    /// <summary>One of the form's choices by its exact name; anything else is left empty.</summary>
    private static T? Choice<T>(string? value) where T : struct, Enum =>
        value is not null && Enum.GetNames<T>().Contains(value) ? Enum.Parse<T>(value) : null;

    public async Task<TemplateDraftDto> DraftTemplateAsync(DraftTemplateDto request, CancellationToken cancellationToken)
    {
        // Only who may save a template may have one drafted (the same rule as ProjectTemplateService).
        EnsureTenantAdmin();

        if (!agents.IsConfigured)
        {
            throw new ServiceUnavailableException("Yapay zekâ servisi bu ortamda açık değil.");
        }

        var model = await _gate.EnsureCompanyAllowsAsync(sendsText: true, cancellationToken);

        // [Required] on the DTO guarantees the text.
        var draft = await _gate.TrackAsync(
            AiAssistant.TemplateDraft, null, model,
            () => agents.DraftTemplateAsync(new TemplateAgentRequest(request.SourceText!.Trim(), model), cancellationToken),
            d => d.Usage,
            cancellationToken);

        var (content, warnings) = TemplateDraftRules.Clean(draft);
        return new TemplateDraftDto(
            TemplateDraftRules.Cut(draft.Name, TemplateDraftRules.MaxName),
            TemplateDraftRules.Cut(draft.Description, TemplateDraftRules.MaxText),
            content,
            warnings,
            draft.ModelName);
    }

    public async Task<DocumentTextDto> ReadDocumentTextAsync(
        Stream? file, string? fileName, long length, CancellationToken cancellationToken)
    {
        // Nothing leaves the backend here: the person sees the text and decides whether to send it to an assistant.
        EnsureTenantAdmin();

        if (file is null || length == 0 || string.IsNullOrWhiteSpace(fileName))
        {
            throw new BusinessRuleException("Dosya seçilmelidir.");
        }
        if (length > TemplateDraftLimits.MaxFileBytes)
        {
            throw new BusinessRuleException("Dosya en fazla 10 MB olabilir.");
        }

        // A .docx is read as a zip, which needs a stream it can seek in.
        using var copy = new MemoryStream();
        await file.CopyToAsync(copy, cancellationToken);
        copy.Position = 0;

        var text = DocumentText.Read(copy, fileName);
        var truncated = text.Length > TemplateDraftLimits.MaxSource;
        return new DocumentTextDto(truncated ? text[..TemplateDraftLimits.MaxSource] : text, truncated);
    }

    private void EnsureTenantAdmin()
    {
        if (currentUser.UserId is null || !currentUser.IsTenantAdmin || currentUser.TenantId is null)
        {
            throw new ForbiddenException(Tenants.TenantSettingsService.TenantAdminRequired);
        }
    }

    /// <summary>
    /// Checks shared by the project's assistants: signed in, project active, service configured, and the company
    /// allows it. sendsText: the assistant sends the person's text to the model provider (all but transcription).
    /// </summary>
    private async Task<(ProjectRef Project, string? CurrentStep, string? Model)> PrepareAsync(
        int projectId, CancellationToken cancellationToken, bool sendsText = true)
    {
        if (currentUser.UserId is null)
        {
            throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");
        }

        var project = await dbContext.GetWritableProjectAsync(projectId, cancellationToken);

        if (!agents.IsConfigured)
        {
            throw new ServiceUnavailableException("Yapay zekâ servisi bu ortamda açık değil.");
        }

        var model = await _gate.EnsureCompanyAllowsAsync(sendsText, cancellationToken);

        // Where the project stands (Faz 8: its status and the work items in progress, in place of the flow step). Sent in
        // the service's "currentStep" field, whose meaning is the same: context for the model, never a record.
        var status = await dbContext.Projects
            .AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => p.Status)
            .SingleAsync(cancellationToken);
        var started = await dbContext.WorkItems
            .AsNoTracking()
            .Where(w => w.ProjectId == projectId
                && (w.Status == WorkItemStatus.InProgress || w.Status == WorkItemStatus.InReview))
            .OrderBy(w => w.Code.Length).ThenBy(w => w.Code)
            .Take(5)
            .Select(w => w.Code + " " + w.Title)
            .ToListAsync(cancellationToken);
        var context = started.Count == 0
            ? $"Durum: {status.ToDisplayName()}"
            : $"Durum: {status.ToDisplayName()}. Devam eden görevler: {string.Join("; ", started)}";

        return (project, context, model);
    }

    /// <summary>Both values 1–5, or neither: a half or out-of-range score is dropped and the person scores it.</summary>
    private static (int? Probability, int? Impact) CheckScore(int? probability, int? impact, List<string> warnings)
    {
        if (probability is null && impact is null)
        {
            return (null, null);
        }

        if (probability is >= RiskRules.MinLevel and <= RiskRules.MaxLevel
            && impact is >= RiskRules.MinLevel and <= RiskRules.MaxLevel)
        {
            return (probability, impact);
        }

        warnings.Add("Önerilen puan geçersizdi; olasılık ve etkiyi siz seçin.");
        return (null, null);
    }

    private static int? ScoreOf(int? probability, int? impact) =>
        probability is { } p && impact is { } i ? RiskRules.Score(p, i) : null;

    private static RiskSeverity? SeverityOf(int? probability, int? impact) =>
        ScoreOf(probability, impact) is { } score ? RiskRules.SeverityOf(score) : null;
}
