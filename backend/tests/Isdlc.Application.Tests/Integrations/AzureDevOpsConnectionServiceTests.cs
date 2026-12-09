using System.Text.Json;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Integrations;
using Isdlc.Application.Integrations.Dtos;
using Isdlc.Application.Tenants;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Domain.Integrations;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Integrations;
using Isdlc.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Integrations;

/// <summary>
/// GET and PUT /integrations/azure-devops: only the company administrator sees and saves the connection, the token is
/// stored encrypted and never returned, an active connection is checked with Azure before it is saved. Each test opens its
/// own company, so Ithinka and Deneme never get a connection. Expectations: docs/azure-devops.md → 6.1, 8, 11.
/// </summary>
[Collection("Database")]
public class AzureDevOpsConnectionServiceTests(DatabaseFixture database)
{
    private const string Url = "https://dev.azure.com/ornek-kurum";
    private const string Token = "pat-ornek-anahtar-1234567890-abcd";

    // One key ring for the whole class, like the API's; a second one plays "the keys were lost".
    private static readonly ISecretProtector Secrets =
        new DataProtectionSecretProtector(new EphemeralDataProtectionProvider());

    private record Company(int TenantId, int AdminId, int MemberId);

    private async Task<Company> CreateCompanyAsync()
    {
        int tenantId;
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            var tenant = new Tenant
            {
                Code = $"ado-{Guid.NewGuid():N}"[..20], Name = "Azure A.Ş.", CreatedAt = DateTime.UtcNow,
            };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var admin = await TestUsers.CreateAsync(database, null, tenantId: tenantId, isTenantAdmin: true);
        var member = await TestUsers.CreateAsync(database, null, tenantId: tenantId);
        return new Company(tenantId, admin.Id, member.Id);
    }

    private async Task<T> AsAsync<T>(
        ICurrentUserService user,
        int tenantId,
        Func<AzureDevOpsConnectionService, Task<T>> action,
        IAzureDevOpsClient? azure = null,
        ISecretProtector? secrets = null)
    {
        await using var scope = database.CreateScope(tenantId);
        var service = new AzureDevOpsConnectionService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            user,
            secrets ?? Secrets,
            azure ?? new FakeAzureDevOpsClient());
        return await action(service);
    }

    private Task<T> AsAdminAsync<T>(
        Company company,
        Func<AzureDevOpsConnectionService, Task<T>> action,
        IAzureDevOpsClient? azure = null,
        ISecretProtector? secrets = null) =>
        AsAsync(new TestUser(company.AdminId, company.TenantId, isTenantAdmin: true), company.TenantId, action, azure, secrets);

    private async Task<AzureDevOpsConnection?> ConnectionAsync(int tenantId)
    {
        await using var scope = database.CreateScope(tenantId);
        return await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>()
            .AzureDevOpsConnections.AsNoTracking().SingleOrDefaultAsync();
    }

    private static SaveAzureDevOpsConnectionDto Save(string? url = Url, string? token = Token, bool isActive = true) =>
        new() { OrganizationUrl = url, Token = token, IsActive = isActive };

    private static void AssertFieldError(FieldValidationException error, string field, string message)
    {
        Assert.Equal([field], error.Errors.Keys);
        Assert.Equal([message], error.Errors[field]);
    }

    [Fact]
    public async Task Get_NoConnection_ReturnsNotConnected()
    {
        var company = await CreateCompanyAsync();

        var connection = await AsAdminAsync(company, s => s.GetAsync(CancellationToken.None));

        Assert.Equal(AzureDevOpsConnectionDto.None, connection);
    }

    [Fact]
    public async Task Save_FirstTime_ChecksWithAzureAndStoresTheTokenEncrypted()
    {
        var company = await CreateCompanyAsync();
        var azure = new FakeAzureDevOpsClient();

        var saved = await AsAdminAsync(company, s => s.SaveAsync(Save(url: Url + "/"), CancellationToken.None), azure);

        Assert.Equal([(Url, Token)], azure.Checks);
        Assert.True(saved.Connected);
        Assert.Equal(Url, saved.OrganizationUrl);
        Assert.Equal("abcd", saved.TokenHint);
        Assert.True(saved.IsActive);
        Assert.NotNull(saved.LastCheckedAt);
        Assert.Null(saved.LastError);
        Assert.Equal(company.AdminId, saved.Actor!.Id);

        var row = await ConnectionAsync(company.TenantId);
        Assert.NotNull(row);
        Assert.DoesNotContain(Token, row.EncryptedToken);
        Assert.Equal(Token, Secrets.TryUnprotect(row.EncryptedToken));
        Assert.Equal(company.AdminId, row.ActorUserId);
    }

    [Fact]
    public async Task SaveAndGet_Answer_NeverContainsTheToken()
    {
        var company = await CreateCompanyAsync();

        var saved = await AsAdminAsync(company, s => s.SaveAsync(Save(), CancellationToken.None));
        var read = await AsAdminAsync(company, s => s.GetAsync(CancellationToken.None));

        Assert.DoesNotContain(Token, JsonSerializer.Serialize(saved));
        Assert.DoesNotContain(Token, JsonSerializer.Serialize(read));
        Assert.Equal(saved, read);
    }

    [Fact]
    public async Task Save_EmptyToken_KeepsTheSavedTokenAndChecksWithIt()
    {
        var company = await CreateCompanyAsync();
        await AsAdminAsync(company, s => s.SaveAsync(Save(), CancellationToken.None));
        var before = await ConnectionAsync(company.TenantId);
        var azure = new FakeAzureDevOpsClient();

        var saved = await AsAdminAsync(
            company, s => s.SaveAsync(Save(url: "https://ornek-kurum.visualstudio.com", token: "  "), CancellationToken.None), azure);

        Assert.Equal([("https://ornek-kurum.visualstudio.com", Token)], azure.Checks);
        Assert.Equal("https://ornek-kurum.visualstudio.com", saved.OrganizationUrl);
        Assert.Equal("abcd", saved.TokenHint);
        Assert.Equal(before!.EncryptedToken, (await ConnectionAsync(company.TenantId))!.EncryptedToken);
    }

    [Fact]
    public async Task Save_NewToken_ReplacesTheSavedOne()
    {
        var company = await CreateCompanyAsync();
        await AsAdminAsync(company, s => s.SaveAsync(Save(), CancellationToken.None));

        var saved = await AsAdminAsync(company, s => s.SaveAsync(Save(token: "yeni-anahtar-wxyz"), CancellationToken.None));

        Assert.Equal("wxyz", saved.TokenHint);
        Assert.Equal("yeni-anahtar-wxyz", Secrets.TryUnprotect((await ConnectionAsync(company.TenantId))!.EncryptedToken));
    }

    [Fact]
    public async Task Save_FirstTimeWithoutToken_IsRefusedOnTheTokenField()
    {
        var company = await CreateCompanyAsync();
        var azure = new FakeAzureDevOpsClient();

        var error = await Assert.ThrowsAsync<FieldValidationException>(() =>
            AsAdminAsync(company, s => s.SaveAsync(Save(token: null), CancellationToken.None), azure));

        AssertFieldError(error, "token", AzureDevOpsRules.TokenRequired);
        Assert.Empty(azure.Checks);
        Assert.Null(await ConnectionAsync(company.TenantId));
    }

    [Fact]
    public async Task Save_NotAnAzureDevOpsAddress_IsRefusedWithoutCallingAnything()
    {
        var company = await CreateCompanyAsync();
        var azure = new FakeAzureDevOpsClient();

        var error = await Assert.ThrowsAsync<FieldValidationException>(() =>
            AsAdminAsync(company, s => s.SaveAsync(Save(url: "https://intranet.local/ado"), CancellationToken.None), azure));

        AssertFieldError(error, "organizationUrl", AzureDevOpsRules.InvalidOrganizationUrl);
        Assert.Empty(azure.Checks);
        Assert.Null(await ConnectionAsync(company.TenantId));
    }

    [Theory]
    [InlineData(AzureDevOpsCheckResult.Unauthorized, "token", AzureDevOpsRules.TokenRefused)]
    [InlineData(AzureDevOpsCheckResult.NotFound, "organizationUrl", AzureDevOpsRules.OrganizationNotFound)]
    public async Task Save_AzureRefuses_IsRefusedOnTheFieldAndNothingIsSaved(
        AzureDevOpsCheckResult result, string field, string message)
    {
        var company = await CreateCompanyAsync();

        var error = await Assert.ThrowsAsync<FieldValidationException>(() =>
            AsAdminAsync(company, s => s.SaveAsync(Save(), CancellationToken.None), new FakeAzureDevOpsClient(result)));

        AssertFieldError(error, field, message);
        Assert.Null(await ConnectionAsync(company.TenantId));
    }

    [Fact]
    public async Task Save_AzureDoesNotAnswer_Is503AndKeepsTheSavedConnection()
    {
        var company = await CreateCompanyAsync();
        await AsAdminAsync(company, s => s.SaveAsync(Save(), CancellationToken.None));

        var error = await Assert.ThrowsAsync<ServiceUnavailableException>(() =>
            AsAdminAsync(
                company,
                s => s.SaveAsync(Save(token: "yeni-anahtar-wxyz"), CancellationToken.None),
                new FakeAzureDevOpsClient(AzureDevOpsCheckResult.Unavailable)));

        Assert.Equal(AzureDevOpsRules.Unavailable, error.Message);
        Assert.Equal(Token, Secrets.TryUnprotect((await ConnectionAsync(company.TenantId))!.EncryptedToken));
    }

    [Fact]
    public async Task Save_SwitchingOff_SkipsTheCheck()
    {
        var company = await CreateCompanyAsync();
        await AsAdminAsync(company, s => s.SaveAsync(Save(), CancellationToken.None));
        var azure = new FakeAzureDevOpsClient(AzureDevOpsCheckResult.Unauthorized);

        var saved = await AsAdminAsync(company, s => s.SaveAsync(Save(token: null, isActive: false), CancellationToken.None), azure);

        Assert.Empty(azure.Checks);
        Assert.False(saved.IsActive);
    }

    [Fact]
    public async Task Save_SavedTokenUnreadable_AsksForANewToken()
    {
        var company = await CreateCompanyAsync();
        await AsAdminAsync(company, s => s.SaveAsync(Save(), CancellationToken.None));
        var otherKeys = new DataProtectionSecretProtector(new EphemeralDataProtectionProvider());

        var error = await Assert.ThrowsAsync<FieldValidationException>(() =>
            AsAdminAsync(company, s => s.SaveAsync(Save(token: null), CancellationToken.None), secrets: otherKeys));

        AssertFieldError(error, "token", AzureDevOpsRules.TokenUnreadable);
    }

    [Fact]
    public async Task Save_AnotherAdmin_BecomesTheActor()
    {
        var company = await CreateCompanyAsync();
        await AsAdminAsync(company, s => s.SaveAsync(Save(), CancellationToken.None));
        var secondAdmin = await TestUsers.CreateAsync(database, null, tenantId: company.TenantId, isTenantAdmin: true);

        var saved = await AsAsync(
            new TestUser(secondAdmin.Id, company.TenantId, isTenantAdmin: true),
            company.TenantId,
            s => s.SaveAsync(Save(token: null), CancellationToken.None));

        Assert.Equal(secondAdmin.Id, saved.Actor!.Id);
        Assert.Equal(secondAdmin.FullName, saved.Actor.FullName);
    }

    [Fact]
    public async Task GetAndSave_NotTenantAdmin_Forbidden()
    {
        var company = await CreateCompanyAsync();
        var member = new TestUser(company.MemberId, company.TenantId);

        var get = await Assert.ThrowsAsync<ForbiddenException>(() =>
            AsAsync(member, company.TenantId, s => s.GetAsync(CancellationToken.None)));
        var save = await Assert.ThrowsAsync<ForbiddenException>(() =>
            AsAsync(member, company.TenantId, s => s.SaveAsync(Save(), CancellationToken.None)));

        Assert.Equal(TenantSettingsService.TenantAdminRequired, get.Message);
        Assert.Equal(TenantSettingsService.TenantAdminRequired, save.Message);
        Assert.Null(await ConnectionAsync(company.TenantId));
    }

    [Fact]
    public async Task Get_PlatformAdmin_Forbidden()
    {
        var company = await CreateCompanyAsync();
        var platformAdmin = await TestUsers.CreateAsync(database, null, isPlatformAdmin: true);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            AsAsync(
                new TestUser(platformAdmin.Id, isPlatformAdmin: true),
                company.TenantId,
                s => s.GetAsync(CancellationToken.None)));
    }
}
