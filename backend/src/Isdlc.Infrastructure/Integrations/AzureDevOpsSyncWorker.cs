using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Integrations;
using Isdlc.Domain.Integrations;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Isdlc.Infrastructure.Integrations;

/// <summary>Settings under "AzureDevOps".</summary>
public class AzureDevOpsSyncOptions
{
    /// <summary>Off: the background synchronization does not run ("Şimdi eşitle" still works).</summary>
    public bool Enabled { get; init; } = true;

    public int SyncIntervalSeconds { get; init; } = 60;
}

/// <summary>
/// Every minute, for every active company with an active connection: writes Azure DevOps's changes into the linked tasks,
/// then sends the tasks changed in Specta.
/// Each company runs in its own DI scope working as that company (ITenantContext.Use, like the seed) and as the user who
/// saved the connection; no query filter is skipped. One company's failure never stops the others.
/// Contract: docs/azure-devops.md → 5.2, 5.3, 9.
/// </summary>
public class AzureDevOpsSyncWorker(
    IServiceScopeFactory scopes, AzureDevOpsSyncOptions options, ILogger<AzureDevOpsSyncWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(10, options.SyncIntervalSeconds)));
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
                logger.LogError(error, "Azure DevOps synchronization could not start this round.");
            }
        }
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        List<int> tenantIds;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // Tenants has no query filter.
            tenantIds = await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().Tenants
                .AsNoTracking()
                .Where(t => t.IsActive)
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
                logger.LogError(error, "Azure DevOps synchronization failed for tenant {TenantId}", tenantId);
            }
        }
    }

    private async Task RunForTenantAsync(int tenantId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantContext>().Use(tenantId);
        var db = services.GetRequiredService<IsdlcDbContext>();

        var connection = await db.AzureDevOpsConnections
            .Where(c => c.IsActive && c.LastError == null)
            .Select(c => new { c.Id, c.ActorUserId, ActorActive = c.ActorUser!.IsActive })
            .SingleOrDefaultAsync(cancellationToken);
        if (connection is null)
        {
            return;
        }

        services.GetRequiredService<IBackgroundUser>().ActAs(connection.ActorUserId, tenantId);

        if (!connection.ActorActive)
        {
            var row = await db.AzureDevOpsConnections.SingleAsync(c => c.Id == connection.Id, cancellationToken);
            row.LastError = AzureDevOpsSyncRules.ActorInactive;
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        // Pull first: a later change in Azure must not be overwritten by sending an earlier one from Specta (4.3).
        var sync = services.GetRequiredService<IAzureDevOpsSyncService>();
        var pull = await sync.PullAsync(null, cancellationToken);
        var push = pull.Blocked is null
            ? await sync.PushPendingAsync(null, null, cancellationToken)
            : new AzureDevOpsPushSummary(0, 0, pull.Blocked);
        if (pull.Pulled > 0 || push.Pushed > 0 || push.Failed > 0 || push.Blocked is not null)
        {
            logger.LogInformation(
                "Azure DevOps synchronization for tenant {TenantId}: {Pulled} pulled, {Pushed} sent, {Failed} failed, stopped: {Blocked}",
                tenantId, pull.Pulled, push.Pushed, push.Failed, push.Blocked ?? "-");
        }
    }
}
