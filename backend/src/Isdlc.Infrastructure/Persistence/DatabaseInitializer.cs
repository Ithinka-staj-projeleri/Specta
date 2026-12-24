using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    /// <summary>
    /// Runs once at startup: applies migrations when asked to (always in development; elsewhere Database:MigrateOnStartup),
    /// seeds Ithinka's own data in development only, then opens the Platform Administrator (docs/multi-tenancy.md → Seed ve
    /// şablon, "Açılış sırası"; docs/deployment.md). Faz 8: there are no templates for other companies; a new company
    /// starts empty (karar 15).
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, bool isDevelopment, bool migrate)
    {
        var seedIthinka = false;
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            if (migrate)
            {
                await db.Database.MigrateAsync();
            }

            // The sample people never go into a real database. Tenants has no query filter; nobody is signed in at startup.
            seedIthinka = isDevelopment && await db.Tenants.AnyAsync(t => t.Id == Tenant.IthinkaId && t.IsActive);
        }

        if (seedIthinka)
        {
            await SeedIthinkaAsync(services);
        }

        // Last, with no company set: the Platform Administrator belongs to none (Faz 6 · T4).
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<PlatformAdminSeeder>().SeedAsync(isDevelopment);
        }
    }

    /// <summary>
    /// Ithinka's own data in its own scope and transaction, so a seed that fails leaves nothing half written: Seed/users.json
    /// and the sample projects. Never another company's.
    /// </summary>
    private static async Task SeedIthinkaAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(Tenant.IthinkaId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();

        await using var transaction = await db.Database.BeginTransactionAsync();

        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>()
            .SeedDevelopmentCompanyAsync();

        await transaction.CommitAsync();
    }
}
