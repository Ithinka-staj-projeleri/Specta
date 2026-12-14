using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Isdlc.Application.Agents;
using Isdlc.Application.Common.Exceptions;
using Microsoft.Extensions.Logging;

namespace Isdlc.Infrastructure.Agents;

/// <summary>Settings under "Agents" (appsettings or Agents__ServiceUrl / Agents__ServiceKey).</summary>
public class AgentOptions
{
    /// <summary>Address of the AI service (ai/, uvicorn). Empty turns the AI features off.</summary>
    public string? ServiceUrl { get; init; }

    /// <summary>Sent as X-Agent-Key; the same value as AGENT_SERVICE_KEY in ai/.env.</summary>
    public string? ServiceKey { get; init; }
}

/// <summary>Calls the agents of the AI service (ai/isdlc_ai/server.py). Any failure becomes a 503 with a Turkish message.</summary>
public class HttpAgentClient(
    HttpClient http, AgentOptions options, TimeProvider timeProvider, ILogger<HttpAgentClient> logger)
    : IAgentClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan HealthCacheTime = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromSeconds(2);
    // A model call with one retry can take a while; an hour of recording takes minutes on a CPU.
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan TranscriptionTimeout = TimeSpan.FromMinutes(30);
    // A long document is a few hundred passages through a local model on a CPU.
    private static readonly TimeSpan IndexTimeout = TimeSpan.FromMinutes(10);

    // The last /health answer; every page load asks for the status, the service is asked at most every 30 s.
    // A single reference, so parallel requests never see a half-written value.
    private HealthCheck? _health;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.ServiceUrl);

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) =>
        (await CheckHealthAsync(cancellationToken)).Available;

    public async Task<bool> IsTranscriptionAvailableAsync(CancellationToken cancellationToken) =>
        (await CheckHealthAsync(cancellationToken)).TranscriptionAvailable;

    public async Task<bool> IsKnowledgeAvailableAsync(CancellationToken cancellationToken) =>
        (await CheckHealthAsync(cancellationToken)).KnowledgeAvailable;

    private async Task<HealthCheck> CheckHealthAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        if (!IsConfigured)
        {
            return new HealthCheck(false, false, false, now);
        }

        if (_health is { } cached && now - cached.CheckedAt < HealthCacheTime)
        {
            return cached;
        }

        ServiceHealth? health = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(HealthTimeout);
            health = await http.GetFromJsonAsync<ServiceHealth>("health", Json, timeout.Token);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogInformation("AI service not available at {Url}: {Message}", options.ServiceUrl, error.Message);
        }

        var check = new HealthCheck(
            health?.ModelConfigured == true, health?.TranscriptionAvailable == true, health?.KnowledgeAvailable == true, now);
        _health = check;
        return check;
    }

    public async Task<MeetingAgentResult> SuggestOpenIssuesAsync(
        MeetingAgentRequest request, CancellationToken cancellationToken)
    {
        var body = await PostAsync<ServiceResponse>(
            "v1/meeting/suggestions",
            new
            {
                projectCode = request.ProjectCode,
                meetingDate = request.MeetingDate,
                notes = request.Notes,
                currentStep = request.CurrentStep,
                model = request.Model,
            },
            cancellationToken);

        return new MeetingAgentResult(
            body.Summary ?? string.Empty,
            (body.Items ?? []).Select(i => new MeetingAgentItem(
                i.Type ?? string.Empty,
                i.Title ?? string.Empty,
                i.Description,
                i.OwnerName,
                i.DueDate,
                i.Evidence ?? string.Empty,
                i.Warnings ?? [])).ToList(),
            body.InvalidCount,
            body.Run?.ModelName ?? string.Empty,
            body.Minutes is { Type: not null } m
                ? new MeetingAgentMinutes(
                    m.Type,
                    m.TypeReason,
                    (m.Participants ?? []).Select(p => new MeetingAgentParticipant(p.Name ?? string.Empty, p.Role)).ToList(),
                    m.Agenda ?? string.Empty,
                    m.Summary,
                    m.NextSteps,
                    m.Warnings ?? [])
                : null,
            UsageOf(body.Usage));
    }

    public async Task<RiskAgentResult> SuggestRisksAsync(RiskAgentRequest request, CancellationToken cancellationToken)
    {
        var body = await PostAsync<RiskServiceResponse>(
            "v1/risk/suggestions",
            new
            {
                projectCode = request.ProjectCode,
                sourceText = request.SourceText,
                currentStep = request.CurrentStep,
                categories = request.Categories,
                model = request.Model,
            },
            cancellationToken);

        return new RiskAgentResult(
            (body.Items ?? []).Select(i => new RiskAgentItem(
                i.Title ?? string.Empty,
                i.Description,
                i.Category,
                i.Probability,
                i.Impact,
                i.AssessmentReason,
                i.Mitigation,
                i.Evidence,
                i.Warnings ?? [])).ToList(),
            body.InvalidCount,
            ModelNameOf(body.Runs),
            UsageOf(body.Usage));
    }

    public async Task<RiskAssessmentAgentResult> AssessRiskAsync(
        RiskAssessmentAgentRequest request, CancellationToken cancellationToken)
    {
        var body = await PostAsync<RiskAssessmentServiceResponse>(
            "v1/risk/assessment",
            new
            {
                projectCode = request.ProjectCode,
                title = request.Title,
                description = request.Description,
                currentStep = request.CurrentStep,
                model = request.Model,
            },
            cancellationToken);

        return new RiskAssessmentAgentResult(
            body.Probability,
            body.Impact,
            body.AssessmentReason,
            body.Mitigation,
            body.Warnings ?? [],
            ModelNameOf(body.Runs),
            UsageOf(body.Usage));
    }

    public async Task<RequestAgentDraft> DraftRequestAsync(RequestAgentRequest request, CancellationToken cancellationToken)
    {
        var body = await PostAsync<RequestServiceResponse>(
            "v1/request/draft",
            new { emailText = request.EmailText, today = request.Today, model = request.Model },
            cancellationToken);

        return new RequestAgentDraft(
            body.Name,
            body.Description,
            body.DueDate,
            body.Warnings ?? [],
            body.Run?.ModelName ?? string.Empty,
            UsageOf(body.Usage),
            body.Type,
            body.Priority);
    }

    public async Task<RequestTriageAgentResult> TriageRequestAsync(
        RequestTriageAgentRequest request, CancellationToken cancellationToken)
    {
        var own = request.Request;
        var body = await PostAsync<TriageServiceResponse>(
            "v1/request/triage",
            new
            {
                model = request.Model,
                request = new
                {
                    code = own.Code, name = own.Name, description = own.Description, type = own.Type,
                    priority = own.Priority, dueDate = own.DueDate,
                },
                others = request.Others.Select(o => new { code = o.Code, name = o.Name, description = o.Description, status = o.Status }),
            },
            cancellationToken);

        return new RequestTriageAgentResult(
            body.Outcome ?? string.Empty,
            body.SuggestedType,
            body.DuplicateOf,
            body.Message,
            body.Run?.ModelName ?? string.Empty,
            UsageOf(body.Usage));
    }

    public async Task<TemplateAgentDraft> DraftTemplateAsync(TemplateAgentRequest request, CancellationToken cancellationToken)
    {
        var body = await PostAsync<TemplateServiceResponse>(
            "v1/template/draft", new { sourceText = request.SourceText, model = request.Model }, cancellationToken);

        return new TemplateAgentDraft(
            body.Name,
            body.Description,
            (body.Milestones ?? []).Select(m => new TemplateAgentMilestone(m.Key ?? string.Empty, m.Name ?? string.Empty, m.Description)).ToList(),
            (body.WorkItems ?? [])
                .Select(w => new TemplateAgentWorkItem(
                    w.Key ?? string.Empty, w.MilestoneKey, w.Title ?? string.Empty, w.Description, w.Priority, w.RequiresApproval))
                .ToList(),
            (body.Links ?? []).Select(l => new TemplateAgentLink(l.WorkItemKey ?? string.Empty, l.WaitsForKey ?? string.Empty)).ToList(),
            body.Warnings ?? [],
            body.Run?.ModelName ?? string.Empty,
            UsageOf(body.Usage));
    }

    public async Task<TemplateGroupResult> GroupTemplateAsync(TemplateGroupRequest request, CancellationToken cancellationToken)
    {
        var body = await PostAsync<TemplateGroupServiceResponse>(
            "v1/template/group",
            new
            {
                flowName = request.FlowName,
                items = request.Items.Select(i => new { key = i.Key, title = i.Title, isDecision = i.IsDecision }),
                model = request.Model,
            },
            cancellationToken);

        return new TemplateGroupResult(
            (body.Milestones ?? []).Select(m => new TemplateAgentMilestone(m.Key ?? string.Empty, m.Name ?? string.Empty, m.Description)).ToList(),
            (body.Assignments ?? [])
                .Select(a => new TemplateGroupAssignment(a.WorkItemKey ?? string.Empty, a.MilestoneKey, a.RequiresApproval))
                .ToList(),
            body.Warnings ?? [],
            body.Run?.ModelName ?? string.Empty,
            UsageOf(body.Usage));
    }

    public async Task<MeetingAgentTranscript> TranscribeAsync(Stream recording, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "v1/meeting/transcribe")
        {
            Content = new StreamContent(recording),
        };
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");

        using var response = await SendAsync(message, TranscriptionTimeout, cancellationToken);
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge)
        {
            // The file itself is the problem ("Kayıt okunamadı..."): the person can pick another one.
            throw new BusinessRuleException(
                await ReadDetailAsync(response, cancellationToken) ?? "Kayıt okunamadı; ses ya da video dosyası seçin.");
        }

        var body = await ReadAsync<TranscriptServiceResponse>(response, cancellationToken);
        return new MeetingAgentTranscript(
            body.Text ?? string.Empty, body.DurationSeconds, body.Language ?? string.Empty, body.Truncated,
            body.ModelName ?? string.Empty, UsageOf(body.Usage));
    }

    public async Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            return [];
        }

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Get, "v1/models");
            using var response = await SendAsync(message, HealthTimeout * 5, cancellationToken);
            var body = await ReadAsync<ModelsServiceResponse>(response, cancellationToken);
            return body.Models ?? [];
        }
        catch (Exception error) when (error is ServiceUnavailableException or JsonException)
        {
            logger.LogInformation("AI service model list not available: {Message}", error.Message);
            return [];
        }
    }

    public async Task<KnowledgeAgentIndexResult> IndexKnowledgeDocumentAsync(
        KnowledgeAgentDocument document, CancellationToken cancellationToken)
    {
        var body = await PostAsync<KnowledgeIndexServiceResponse>(
            "v1/knowledge/documents",
            new { tenantId = document.TenantId, documentId = document.DocumentId, title = document.Title, text = document.Text },
            cancellationToken,
            IndexTimeout);

        return new KnowledgeAgentIndexResult(body.ChunkCount, body.EmbeddingModel ?? string.Empty);
    }

    public async Task RemoveKnowledgeDocumentAsync(int tenantId, int documentId, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Delete, $"v1/knowledge/tenants/{tenantId}/documents/{documentId}");
        using var response = await SendAsync(message, CallTimeout, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            await ReadAsync<object>(response, cancellationToken);
        }
    }

    public async Task<KnowledgeAgentAnswer> AskKnowledgeAsync(
        KnowledgeAgentQuestion question, CancellationToken cancellationToken)
    {
        var body = await PostAsync<KnowledgeAskServiceResponse>(
            "v1/knowledge/ask",
            new { tenantId = question.TenantId, question = question.Question, model = question.Model },
            cancellationToken);

        return new KnowledgeAgentAnswer(
            body.Found,
            body.Answer,
            (body.Sources ?? [])
                .Select(s => new KnowledgeAgentSource(s.DocumentId, s.ChunkIndex, s.Text ?? string.Empty, s.Score))
                .ToList(),
            body.Warnings ?? [],
            body.Run?.ModelName ?? string.Empty,
            UsageOf(body.Usage));
    }

    public async Task<ChatAgentReply> ReplyInChatAsync(ChatAgentRequest request, CancellationToken cancellationToken)
    {
        var body = await PostAsync<ChatReplyServiceResponse>(
            "v1/chat/reply",
            new
            {
                tenantId = request.TenantId,
                messages = request.Messages.Select(m => new { author = m.Author, isAssistant = m.IsAssistant, text = m.Text }),
                projectContext = request.ProjectContext,
                useKnowledge = request.UseKnowledge,
                model = request.Model,
            },
            cancellationToken);

        return new ChatAgentReply(
            body.Answer ?? string.Empty,
            (body.Sources ?? [])
                .Select(s => new KnowledgeAgentSource(s.DocumentId, s.ChunkIndex, s.Text ?? string.Empty, s.Score))
                .ToList(),
            body.Warnings ?? [],
            body.Run?.ModelName ?? string.Empty,
            UsageOf(body.Usage));
    }

    /// <summary>Sends JSON with the service key; any failure becomes a 503 with a Turkish message.</summary>
    private async Task<TResponse> PostAsync<TResponse>(
        string path, object payload, CancellationToken cancellationToken, TimeSpan? timeLimit = null)
        where TResponse : class
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(payload, options: Json),
        };

        using var response = await SendAsync(message, timeLimit ?? CallTimeout, cancellationToken);
        return await ReadAsync<TResponse>(response, cancellationToken);
    }

    /// <summary>Adds the service key and a time limit; a service that does not answer becomes a 503.</summary>
    private async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage message, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(options.ServiceKey))
        {
            message.Headers.Add("X-Agent-Key", options.ServiceKey);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeLimit);
        try
        {
            // The whole answer is read here, so it is still there after the time limit is disposed.
            return await http.SendAsync(message, HttpCompletionOption.ResponseContentRead, timeout.Token);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(error, "AI service not reachable at {Url}", options.ServiceUrl);
            throw new ServiceUnavailableException("Yapay zekâ servisine şu an ulaşılamıyor. Biraz sonra tekrar deneyin.");
        }
    }

    /// <summary>The service writes Turkish messages for the user in "detail" (model busy, quota...).</summary>
    private async Task<TResponse> ReadAsync<TResponse>(HttpResponseMessage response, CancellationToken cancellationToken)
        where TResponse : class
    {
        if (!response.IsSuccessStatusCode)
        {
            var detail = await ReadDetailAsync(response, cancellationToken);
            logger.LogWarning("AI service answered {Status}: {Detail}", (int)response.StatusCode, detail);
            throw new ServiceUnavailableException(
                response.StatusCode == HttpStatusCode.ServiceUnavailable && detail is not null
                    ? detail
                    : "Yapay zekâ servisi isteği işleyemedi. Biraz sonra tekrar deneyin.");
        }

        return await response.Content.ReadFromJsonAsync<TResponse>(Json, cancellationToken)
            ?? throw new ServiceUnavailableException("Yapay zekâ servisinden boş cevap geldi.");
    }

    /// <summary>What the request used; null when the service did not report it (an older service).</summary>
    private static AgentUsage? UsageOf(ServiceUsage? usage) =>
        usage is { Model: { Length: > 0 } model }
            ? new AgentUsage(model, usage.InputTokens, usage.OutputTokens, usage.AudioSeconds)
            : null;

    /// <summary>The model of the last call; every task of one request uses the same model.</summary>
    private static string ModelNameOf(List<ServiceRun>? runs) => runs?.LastOrDefault()?.ModelName ?? string.Empty;

    private static async Task<string?> ReadDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ServiceError>(Json, cancellationToken);
            // FastAPI's own 422 has a list in "detail"; only a plain message is passed on.
            return problem?.Detail is { ValueKind: JsonValueKind.String } detail ? detail.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Shapes of the AI service's JSON (camelCase, see ai/isdlc_ai/server.py).
    private record ServiceResponse(
        string? Summary, List<ServiceItem>? Items, int InvalidCount, ServiceRun? Run, ServiceMinutes? Minutes, ServiceUsage? Usage);

    private record ServiceMinutes(
        string? Type,
        string? TypeReason,
        List<ServiceParticipant>? Participants,
        string? Agenda,
        string? Summary,
        string? NextSteps,
        List<string>? Warnings);

    private record ServiceParticipant(string? Name, string? Role);

    private record ServiceItem(
        string? Type, string? Title, string? Description, string? OwnerName, DateOnly? DueDate, string? Evidence, List<string>? Warnings);

    private record ServiceRun(string? ModelName);

    private record RiskServiceResponse(
        List<RiskServiceItem>? Items, int InvalidCount, List<ServiceRun>? Runs, ServiceUsage? Usage);

    private record RiskServiceItem(
        string? Title,
        string? Description,
        string? Category,
        int? Probability,
        int? Impact,
        string? AssessmentReason,
        string? Mitigation,
        string? Evidence,
        List<string>? Warnings);

    private record RiskAssessmentServiceResponse(
        int? Probability, int? Impact, string? AssessmentReason, string? Mitigation, List<string>? Warnings,
        List<ServiceRun>? Runs, ServiceUsage? Usage);

    private record RequestServiceResponse(
        string? Name,
        string? Description,
        string? Type,
        string? Priority,
        DateOnly? DueDate,
        List<string>? Warnings,
        ServiceRun? Run,
        ServiceUsage? Usage);

    private record TriageServiceResponse(
        string? Outcome, string? SuggestedType, string? DuplicateOf, string? Message, ServiceRun? Run, ServiceUsage? Usage);

    private record TemplateServiceResponse(
        string? Name,
        string? Description,
        List<TemplateServiceMilestone>? Milestones,
        List<TemplateServiceWorkItem>? WorkItems,
        List<TemplateServiceLink>? Links,
        List<string>? Warnings,
        ServiceRun? Run,
        ServiceUsage? Usage);

    private record TemplateServiceMilestone(string? Key, string? Name, string? Description);

    private record TemplateServiceWorkItem(
        string? Key, string? MilestoneKey, string? Title, string? Description, string? Priority, bool RequiresApproval);

    private record TemplateServiceLink(string? WorkItemKey, string? WaitsForKey);

    private record TemplateGroupServiceResponse(
        List<TemplateServiceMilestone>? Milestones,
        List<TemplateGroupServiceAssignment>? Assignments,
        List<string>? Warnings,
        ServiceRun? Run,
        ServiceUsage? Usage);

    private record TemplateGroupServiceAssignment(string? WorkItemKey, string? MilestoneKey, bool RequiresApproval);

    private record TranscriptServiceResponse(
        string? Text, int DurationSeconds, string? Language, bool Truncated, string? ModelName, ServiceUsage? Usage);

    private record ServiceUsage(string? Model, int? InputTokens, int? OutputTokens, int? AudioSeconds);

    private record ModelsServiceResponse(List<string>? Models, string? DefaultModel);

    private record ServiceError(JsonElement? Detail);

    private record KnowledgeIndexServiceResponse(int ChunkCount, string? EmbeddingModel);

    private record KnowledgeAskServiceResponse(
        bool Found,
        string? Answer,
        List<KnowledgeServiceSource>? Sources,
        List<string>? Warnings,
        ServiceRun? Run,
        ServiceUsage? Usage);

    private record KnowledgeServiceSource(int DocumentId, int ChunkIndex, string? Text, double Score);

    private record ChatReplyServiceResponse(
        string? Answer, List<KnowledgeServiceSource>? Sources, List<string>? Warnings, ServiceRun? Run, ServiceUsage? Usage);

    private record ServiceHealth(string? Status, bool ModelConfigured, bool TranscriptionAvailable, bool KnowledgeAvailable);

    private sealed record HealthCheck(
        bool Available, bool TranscriptionAvailable, bool KnowledgeAvailable, DateTimeOffset CheckedAt);
}
