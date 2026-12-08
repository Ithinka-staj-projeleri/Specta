using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence.Seeding;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Infrastructure.Persistence;

public static class DatabaseInitializer
{
    /// <summary>
    /// Runs once at startup: applies migrations (development only), then seeds Ithinka's own data
    /// (docs/multi-tenancy.md → Seed ve şablon, "Açılış sırası"). Faz 8: there are no templates for other companies;
    /// a new company starts empty (karar 15).
    /// </summary>
    public static async Task InitializeDatabaseAsync(this IServiceProvider services, bool isDevelopment)
    {
        bool ithinkaIsActive;
        await using (var scope = services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            if (isDevelopment)
            {
                await db.Database.MigrateAsync();
            }

            // Tenants has no query filter; nobody is signed in at startup.
            ithinkaIsActive = await db.Tenants.AnyAsync(t => t.Id == Tenant.IthinkaId && t.IsActive);
        }

        if (ithinkaIsActive)
        {
            await SeedIthinkaAsync(services, isDevelopment);
        }

        // Last, with no company set: the Platform Administrator belongs to none (Faz 6 · T4).
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<PlatformAdminSeeder>().SeedAsync(isDevelopment);
        }
    }

    /// <summary>
    /// Ithinka's own data in its own scope and transaction, so a seed that fails leaves nothing half written: Seed/users.json
    /// and the sample projects (development only). Never another company's.
    /// </summary>
    private static async Task SeedIthinkaAsync(IServiceProvider services, bool isDevelopment)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(Tenant.IthinkaId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();

        await using var transaction = await db.Database.BeginTransactionAsync();

        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>()
            .SeedDevelopmentCompanyAsync(includeSampleProjects: isDevelopment);

        await transaction.CommitAsync();
    }
}
