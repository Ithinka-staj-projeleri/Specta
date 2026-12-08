using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.QuestionBank;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence.Seeding;
using Isdlc.Infrastructure.QuestionBank;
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

        await AddMissingQuestionSetsAsync(services);

        // Last, with no company set: the Platform Administrator belongs to none (Faz 6 · T4).
        await using (var scope = services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<PlatformAdminSeeder>().SeedAsync(isDevelopment);
        }
    }

    /// <summary>
    /// Every other company has the three question set types (Faz 8 · B6-1): a company opened before B6 gets them empty, as a
    /// new company does. Ithinka's come from its seed files above. A company that has them all is not written to.
    /// </summary>
    private static async Task AddMissingQuestionSetsAsync(IServiceProvider services)
    {
        List<int> tenantIds;
        await using (var scope = services.CreateAsyncScope())
        {
            // Tenants has no query filter; nobody is signed in at startup.
            tenantIds = await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().Tenants
                .Where(t => t.Id != Tenant.IthinkaId)
                .Select(t => t.Id)
                .ToListAsync();
        }

        foreach (var tenantId in tenantIds)
        {
            await using var scope = services.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(tenantId);
            if (await scope.ServiceProvider.GetRequiredService<IQuestionSetDefaults>().AddMissingAsync(default) > 0)
            {
                await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().SaveChangesAsync();
            }
        }
    }

    /// <summary>
    /// Ithinka's own data in its own scope and transaction, so a seed that fails leaves nothing half written: its question
    /// sets (kept in line with Seed/question-sets while Ithinka has not changed them), and Seed/users.json and the sample
    /// projects (development only). Never another company's.
    /// </summary>
    private static async Task SeedIthinkaAsync(IServiceProvider services, bool isDevelopment)
    {
        await using var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(Tenant.IthinkaId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();

        await using var transaction = await db.Database.BeginTransactionAsync();

        await scope.ServiceProvider.GetRequiredService<QuestionSetSeeder>().SeedAsync();
        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>()
            .SeedDevelopmentCompanyAsync(includeSampleProjects: isDevelopment);

        await transaction.CommitAsync();
    }
}
