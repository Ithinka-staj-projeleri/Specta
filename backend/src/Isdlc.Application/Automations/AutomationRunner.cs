using Isdlc.Application.Agents;
using Isdlc.Application.Automations.Dtos;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Automations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Isdlc.Application.Automations;

/// <summary>
/// The part every automation shares (docs/automations.md → 3): which automations are on, the pending runs, attempts and
/// failures, "Tekrar dene". Used by the background worker (one company per scope) and by the cards.
/// </summary>
public interface IAutomationRunner
{
    /// <summary>
    /// Adds pending runs for the new records of every automation the company switched on. Nothing when the AI service is
    /// not configured or the company does not let the assistants send text. Returns how many were added.
    /// </summary>
    Task<int> QueueAsync(CancellationToken cancellationToken);

    /// <summary>The company's pending runs, oldest first.</summary>
    Task<IReadOnlyList<PendingAutomationRun>> ListPendingAsync(int limit, CancellationToken cancellationToken);

    /// <summary>
    /// Runs one pending run; the scope acts as PendingAutomationRun.ActAsUserId. A failed call is written on the run and
    /// tried again by the next pass, at most AutomationRules.MaxAttempts times. Never throws for the AI service.
    /// </summary>
    Task RunAsync(int runId, CancellationToken cancellationToken);
}

public class AutomationRunner(
    IApplicationDbContext dbContext,
    ITenantContext tenantContext,
    IAgentClient agents,
    IEnumerable<IAutomationHandler> handlers,
    TimeProvider timeProvider,
    ILogger<AutomationRunner> logger) : IAutomationRunner
{
    public async Task<int> QueueAsync(CancellationToken cancellationToken)
    {
        // The worker queues with nobody signed in, so the company is the scope's (ITenantContext), not the user's.
        var switches = tenantContext.TenantId is { } tenantId
            ? await dbContext.Tenants.AsNoTracking()
                .Where(t => t.Id == tenantId)
                .Select(t => new CompanyAiRules.Settings(t.AiEnabled, t.AiDataSharingAllowed))
                .SingleOrDefaultAsync(cancellationToken)
            : null;
        if (!agents.IsConfigured || switches is null || !CompanyAiRules.MaySendText(switches))
        {
            return 0;
        }

        var enabled = await dbContext.AutomationSettings.AsNoTracking()
            .Where(s => s.IsEnabled)
            .Select(s => s.Kind)
            .ToListAsync(cancellationToken);

        var since = timeProvider.GetUtcNow().UtcDateTime - AutomationRules.NewRecordWindow;
        var added = 0;
        foreach (var handler in handlers.Where(h => enabled.Contains(h.Kind)))
        {
            added += await handler.QueueAsync(since, cancellationToken);
        }

        return added;
    }

    public async Task<IReadOnlyList<PendingAutomationRun>> ListPendingAsync(int limit, CancellationToken cancellationToken) =>
        await dbContext.AutomationRuns.AsNoTracking()
            .Where(r => r.Status == AutomationRunStatus.Pending)
            .OrderBy(r => r.Id)
            .Take(limit)
            .Select(r => new PendingAutomationRun(
                r.Id, r.Kind, r.MeetingId != null ? r.Meeting!.CreatedById : r.Project.CreatedById))
            .ToListAsync(cancellationToken);

    public async Task RunAsync(int runId, CancellationToken cancellationToken)
    {
        var run = await dbContext.AutomationRuns.SingleOrDefaultAsync(r => r.Id == runId, cancellationToken);
        if (run is null || run.Status != AutomationRunStatus.Pending)
        {
            return;
        }

        var handler = handlers.Single(h => h.Kind == run.Kind);

        // Counted before the call, so a call that breaks everything is not tried forever.
        run.Attempts++;
        await dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            await handler.ExecuteAsync(run, cancellationToken);
        }
        catch (Exception error) when (error is ServiceUnavailableException or BusinessRuleException)
        {
            await FailAsync(run, error.Message, cancellationToken);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            logger.LogError(error, "Automation run {RunId} ({Kind}) failed", run.Id, run.Kind);
            await FailAsync(run, AutomationRules.FailedMessage, cancellationToken);
        }
    }

    private async Task FailAsync(AutomationRun run, string error, CancellationToken cancellationToken)
    {
        // The handler may have changed the run before it failed; only the failure is kept.
        if (dbContext.Entry(run).State == EntityState.Modified)
        {
            await dbContext.Entry(run).ReloadAsync(cancellationToken);
        }

        run.LastError = AutomationRules.Cut(error, AutomationRun.MaxErrorLength);
        if (run.Attempts >= AutomationRules.MaxAttempts)
        {
            run.Status = AutomationRunStatus.Failed;
            run.CompletedAt = timeProvider.GetUtcNow().UtcDateTime;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
