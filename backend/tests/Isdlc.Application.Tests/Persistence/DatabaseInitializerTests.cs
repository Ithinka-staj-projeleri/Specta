using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Persistence;

/// <summary>The first start of the published app on an empty database (docs/deployment.md).</summary>
[Collection("Database")]
public class DatabaseInitializerTests(DatabaseFixture database)
{
    [Fact]
    public async Task Initialize_Published_OpensOnlyThePlatformAdministrator()
    {
        await using var services = Published("PublishedFirstStart");

        // Twice: a restart adds nothing.
        await services.InitializeDatabaseAsync(isDevelopment: false, migrate: true);
        await services.InitializeDatabaseAsync(isDevelopment: false, migrate: true);

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
        var user = Assert.Single(await db.Users.IgnoreQueryFilters().ToListAsync());
        Assert.Equal("yonetici@ornek-sirket.com", user.Email);
        Assert.True(user.IsPlatformAdmin);
        Assert.True(user.MustChangePassword);
        Assert.False(await db.Projects.IgnoreQueryFilters().AnyAsync());
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task Initialize_PublishedWithoutMigrate_DoesNotTouchTheDatabase()
    {
        await using var services = Published("PublishedNotMigrated");

        await Assert.ThrowsAnyAsync<Exception>(() => services.InitializeDatabaseAsync(isDevelopment: false, migrate: false));

        await using var scope = services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().Database.CanConnectAsync());
    }

    private ServiceProvider Published(string databaseName) => new ServiceCollection()
        .AddLogging()
        .AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = database.ConnectionStringTo(databaseName),
            ["Platform:AdminEmail"] = "yonetici@ornek-sirket.com",
            ["Platform:AdminPassword"] = "Ilk-Parola-12345",
        }).Build())
        .AddScoped<ICurrentUserService>(_ => new TestUser(0, Tenant.IthinkaId))
        .BuildServiceProvider();
}
