using Isdlc.Application.Agents;
using Isdlc.Application.Automations;
using Isdlc.Application.Automations.Dtos;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Isdlc.Infrastructure.Automations;

/// <summary>Settings under "Automations".</summary>
public class AutomationOptions
{
    /// <summary>Off: no automation runs, whatever the companies switched on.</summary>
    public bool Enabled { get; init; } = true;

    public int IntervalSeconds { get; init; } = 20;
}

/// <summary>
/// The automations' trigger (docs/automations.md → 3): every few seconds, for every active company that lets the assistants
/// send text, adds a pending run for each new record of the automations it switched on, then runs the pending ones.
/// Each company runs in its own DI scope working as that company (ITenantContext.Use, like the seed), and each run as the
/// user who created its record; no query filter is skipped. One company's or one run's failure never stops the others.
/// </summary>
public class AutomationWorker(
    IServiceScopeFactory scopes, AutomationOptions options, ILogger<AutomationWorker> logger) : BackgroundService
{
    /// <summary>Runs per company in one pass; the rest wait for the next one.</summary>
    private const int BatchSize = 10;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(5, options.IntervalSeconds)));
        // The first run waits one interval, so startup (migrations, seed) is over.
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                // The database cannot be reached for a moment. Left uncaught, it would stop the whole API.
                logger.LogError(error, "The automations could not start this round.");
            }
        }
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        List<int> tenantIds;
        await using (var scope = scopes.CreateAsyncScope())
        {
            if (!scope.ServiceProvider.GetRequiredService<IAgentClient>().IsConfigured)
            {
                return;
            }

            // Tenants has no query filter; only companies that let the assistants send text are looked at.
            tenantIds = await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().Tenants
                .AsNoTracking()
                .Where(t => t.IsActive && t.AiEnabled && t.AiDataSharingAllowed)
                .Select(t => t.Id)
                .ToListAsync(cancellationToken);
        }

        foreach (var tenantId in tenantIds)
        {
            try
            {
                await RunForTenantAsync(tenantId, cancellationToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                logger.LogError(error, "Automations failed for tenant {TenantId}", tenantId);
            }
        }
    }

    private async Task RunForTenantAsync(int tenantId, CancellationToken cancellationToken)
    {
        IReadOnlyList<PendingAutomationRun> pending;
        await using (var scope = scopes.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(tenantId);
            var runner = scope.ServiceProvider.GetRequiredService<IAutomationRunner>();
            await runner.QueueAsync(cancellationToken);
            pending = await runner.ListPendingAsync(BatchSize, cancellationToken);
        }

        foreach (var run in pending)
        {
            // A scope per run: its DbContext and the user it acts as never leak into the next one.
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            services.GetRequiredService<ITenantContext>().Use(tenantId);
            services.GetRequiredService<IBackgroundUser>().ActAs(run.ActAsUserId, tenantId);
            try
            {
                await services.GetRequiredService<IAutomationRunner>().RunAsync(run.Id, cancellationToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                logger.LogError(error, "Automation run {RunId} failed for tenant {TenantId}", run.Id, tenantId);
            }
        }
    }
}
