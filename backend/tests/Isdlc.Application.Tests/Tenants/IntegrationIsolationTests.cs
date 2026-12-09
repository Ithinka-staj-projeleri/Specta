using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Integrations;
using Isdlc.Application.Integrations.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Application.Tests.Integrations;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Integrations;
using Isdlc.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Tenants;

/// <summary>
/// Faz 9 separation: one company's Azure DevOps connection (address, token) is never seen or changed by another company.
/// Both companies are opened by the test. Rules: docs/azure-devops.md → 9.
/// </summary>
[Collection("Database")]
public class IntegrationIsolationTests(DatabaseFixture database)
{
    private static readonly ISecretProtector Secrets =
        new DataProtectionSecretProtector(new EphemeralDataProtectionProvider());

    private sealed record Company(int TenantId, int AdminId);

    private async Task<Company> OpenCompanyAsync()
    {
        int tenantId;
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            var tenant = new Tenant { Code = $"ayrim-{Guid.NewGuid():N}"[..20], Name = "Ayrım A.Ş.", CreatedAt = DateTime.UtcNow };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var admin = await TestUsers.CreateAsync(database, null, tenantId: tenantId, isTenantAdmin: true);
        return new Company(tenantId, admin.Id);
    }

    private async Task<T> AsAdminAsync<T>(
        Company company, Func<AzureDevOpsConnectionService, Task<T>> action, FakeAzureDevOpsClient? azure = null)
    {
        await using var scope = database.CreateScope(company.TenantId);
        return await action(new AzureDevOpsConnectionService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(company.AdminId, company.TenantId, isTenantAdmin: true),
            Secrets,
            azure ?? new FakeAzureDevOpsClient()));
    }

    private static SaveAzureDevOpsConnectionDto Save(string url, string? token) =>
        new() { OrganizationUrl = url, Token = token, IsActive = true };

    [Fact]
    public async Task Get_OtherCompanysConnection_IsNotSeen()
    {
        var a = await OpenCompanyAsync();
        var b = await OpenCompanyAsync();
        await AsAdminAsync(a, s => s.SaveAsync(Save("https://dev.azure.com/sirket-a", "anahtar-a-1111"), CancellationToken.None));

        var seenByB = await AsAdminAsync(b, s => s.GetAsync(CancellationToken.None));

        Assert.Equal(AzureDevOpsConnectionDto.None, seenByB);
    }

    [Fact]
    public async Task Save_SecondCompany_GetsItsOwnConnectionAndLeavesTheOtherAlone()
    {
        var a = await OpenCompanyAsync();
        var b = await OpenCompanyAsync();
        await AsAdminAsync(a, s => s.SaveAsync(Save("https://dev.azure.com/ortak", "anahtar-a-1111"), CancellationToken.None));

        // B has no connection of its own, so an empty token must not borrow A's.
        var azure = new FakeAzureDevOpsClient();
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            AsAdminAsync(b, s => s.SaveAsync(Save("https://dev.azure.com/ortak", null), CancellationToken.None), azure));
        Assert.Empty(azure.Checks);

        // Two companies may connect the same organization; each keeps its own token.
        await AsAdminAsync(b, s => s.SaveAsync(Save("https://dev.azure.com/ortak", "anahtar-b-2222"), CancellationToken.None));

        Assert.Equal("1111", (await AsAdminAsync(a, s => s.GetAsync(CancellationToken.None))).TokenHint);
        Assert.Equal("2222", (await AsAdminAsync(b, s => s.GetAsync(CancellationToken.None))).TokenHint);

        await using var scope = database.CreateScope();
        // tenant: the test checks every company's rows
        var rows = await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().AzureDevOpsConnections
            .IgnoreQueryFilters()
            .Where(c => c.TenantId == a.TenantId || c.TenantId == b.TenantId)
            .ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal("anahtar-a-1111", Secrets.TryUnprotect(rows.Single(r => r.TenantId == a.TenantId).EncryptedToken));
        Assert.Equal("anahtar-b-2222", Secrets.TryUnprotect(rows.Single(r => r.TenantId == b.TenantId).EncryptedToken));
    }
}
