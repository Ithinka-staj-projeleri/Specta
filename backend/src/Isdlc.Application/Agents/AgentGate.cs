using System.Diagnostics;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Agents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Isdlc.Application.Agents;

/// <summary>
/// What every call to the AI service shares, whichever module makes it (the assistants in AgentService, the Bilgi Bankası):
/// the company's switches and monthly token limit, and the usage record (Faz 7 · A9). Built by the service that uses it.
/// </summary>
public class AgentGate(IApplicationDbContext dbContext, ICurrentUserService currentUser, ILogger? logger = null)
{
    private readonly ILogger _logger = logger ?? NullLogger.Instance;

    public sealed record CompanyAi(CompanyAiRules.Settings Switches, string? Model, int? MonthlyTokenLimit);

    /// <summary>
    /// The service is never called for a company that switched the assistant off, or whose monthly token limit is used
    /// up (text assistants only; work on the service's own machine costs no tokens): 503. Returns the company's model
    /// (null: the default). sendsText: the assistant sends the person's text to the model provider.
    /// </summary>
    public async Task<string?> EnsureCompanyAllowsAsync(bool sendsText, CancellationToken cancellationToken)
    {
        var company = await CompanyAiAsync(cancellationToken);
        var allowed = sendsText
            ? CompanyAiRules.MaySendText(company.Switches)
            : CompanyAiRules.MayTranscribe(company.Switches);
        if (!allowed)
        {
            throw new ServiceUnavailableException(CompanyAiRules.ClosedMessage);
        }

        if (sendsText && company.MonthlyTokenLimit is { } limit)
        {
            var used = await dbContext.AiUsages.TokensInMonthAsync(AiUsageRules.MonthOf(DateTime.UtcNow), cancellationToken);
            if (used >= limit)
            {
                throw new ServiceUnavailableException(AiUsageRules.LimitReachedMessage);
            }
        }

        return company.Model;
    }

    /// <summary>The signed-in user's company AI settings; nobody signed in (or no company) means both switches off.</summary>
    public async Task<CompanyAi> CompanyAiAsync(CancellationToken cancellationToken)
    {
        var off = new CompanyAi(CompanyAiRules.Settings.Off, null, null);
        if (currentUser.TenantId is not { } tenantId)
        {
            return off;
        }

        // Tenants has no query filter; the company is the one of the signed-in user.
        return await dbContext.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new CompanyAi(
                new CompanyAiRules.Settings(t.AiEnabled, t.AiDataSharingAllowed), t.AiModel, t.AiMonthlyTokenLimit))
            .SingleOrDefaultAsync(cancellationToken)
            ?? off;
    }

    /// <summary>
    /// Calls the service and writes what it used to AiUsage (Faz 7 · A9), a failed call too. Writing the record never
    /// breaks the assistant: a failure is logged and the answer is still returned.
    /// </summary>
    public async Task<T> TrackAsync<T>(
        AiAssistant assistant,
        int? projectId,
        string? requestedModel,
        Func<Task<T>> call,
        Func<T, AgentUsage?> usageOf,
        CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        T result;
        try
        {
            result = await call();
        }
        catch (Exception error) when (error is ServiceUnavailableException or BusinessRuleException)
        {
            await RecordAsync(assistant, projectId, null, requestedModel, false, started, cancellationToken);
            throw;
        }

        await RecordAsync(assistant, projectId, usageOf(result), requestedModel, true, started, cancellationToken);
        return result;
    }

    private async Task RecordAsync(
        AiAssistant assistant,
        int? projectId,
        AgentUsage? usage,
        string? requestedModel,
        bool succeeded,
        long started,
        CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
        {
            return;
        }

        var model = usage?.Model ?? requestedModel ?? string.Empty;
        var record = new AiUsage
        {
            UserId = userId,
            ProjectId = projectId,
            Assistant = assistant,
            Model = model.Length > AiUsage.MaxModelLength ? model[..AiUsage.MaxModelLength] : model,
            InputTokens = usage?.InputTokens,
            OutputTokens = usage?.OutputTokens,
            AudioSeconds = usage?.AudioSeconds,
            DurationMs = (int)Math.Min(int.MaxValue, Stopwatch.GetElapsedTime(started).TotalMilliseconds),
            Succeeded = succeeded,
            CreatedAt = DateTime.UtcNow,
        };

        dbContext.AiUsages.Add(record);
        try
        {
            await dbContext.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception error)
        {
            dbContext.Entry(record).State = EntityState.Detached;
            _logger.LogError(error, "AI usage could not be written for {Assistant}", assistant);
        }
    }
}
