using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Automations;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Automations;

/// <summary>"Tekrar dene" on a card, the same for every automation.</summary>
public static class AutomationRetry
{
    /// <summary>A failed run starts again (400 when it did not fail or its record no longer waits for it).</summary>
    public static async Task RetryAsync(
        this IApplicationDbContext dbContext, AutomationRun run, CancellationToken cancellationToken)
    {
        if (run.Status != AutomationRunStatus.Failed)
        {
            throw new BusinessRuleException(AutomationRules.RetryOnlyFailedMessage);
        }

        var status = await dbContext.Projects.AsNoTracking()
            .Where(p => p.Id == run.ProjectId)
            .Select(p => p.Status)
            .SingleAsync(cancellationToken);
        if (!AutomationRules.CanRetry(run.Kind, status))
        {
            throw new BusinessRuleException("Bu kayıt artık otomasyonu beklemiyor; yeniden denenemez.");
        }

        run.Status = AutomationRunStatus.Pending;
        run.Attempts = 0;
        run.LastError = null;
        run.CompletedAt = null;
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
