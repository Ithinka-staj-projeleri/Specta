using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;
using Isdlc.Application.Identity.Dtos;
using Isdlc.Application.Projects;
using Isdlc.Application.Projects.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Application.Tests.Projects;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Tenants;

/// <summary>
/// Faz 7 · A10 separation: what one company's administrator configures (request fields, permissions) never reaches
/// another company. Both companies are opened by the test; Ithinka's and Deneme's configuration is never changed.
/// Faz 8: the flow is gone, so its tests went with it.
/// Rules: docs/configurability.md, docs/multi-tenancy.md.
/// </summary>
[Collection("Database")]
public class ConfigurabilityIsolationTests(DatabaseFixture database)
{
    private sealed record Company(int TenantId, int AdminId, int AnalystId);

    private sealed class NoCache : IAccountStatusCache
    {
        public void Forget(int userId, int? tenantId) { }
    }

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

        var admin = await TestUsers.CreateAsync(database, null, permission: Permission.Analysis, tenantId: tenantId, isTenantAdmin: true);
        var analyst = await TestUsers.CreateAsync(database, null, permission: Permission.Analysis, tenantId: tenantId);
        return new Company(tenantId, admin.Id, analyst.Id);
    }

    private async Task<T> FieldsAsync<T>(Company company, Func<ICustomFieldService, Task<T>> action)
    {
        await using var scope = database.CreateScope(company.TenantId);
        return await action(new CustomFieldService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(company.AdminId, company.TenantId, isTenantAdmin: true)));
    }

    private async Task<ProjectDto> OpenRequestAsync(Company company)
    {
        await using var scope = database.CreateScope(company.TenantId);
        var service = new ProjectService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(company.AdminId, company.TenantId, isTenantAdmin: true), new RecordingNotificationService());
        return await service.CreateAsync(CreateProjectDtoTests.Valid() with { AssigneeIds = null }, default);
    }

    private async Task<T> UsersAsync<T>(Company company, Func<IUserAdminService, Task<T>> action)
    {
        await using var scope = database.CreateScope(company.TenantId);
        return await action(new UserAdminService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(company.AdminId, company.TenantId, isTenantAdmin: true),
            scope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
            new NoCache(),
            TimeProvider.System, new NoPasswordLinks()));
    }

    private static CreateCustomFieldDto Region() => new()
    {
        Key = "bolge", Label = "Bölge", Type = CustomFieldType.Select, Options = ["Marmara", "Ege"], IsRequired = true,
    };

    // ---- Request fields ----

    [Fact]
    public async Task CustomField_RequiredInOneCompany_TheOtherOpensRequestsWithoutIt()
    {
        var a = await OpenCompanyAsync();
        var b = await OpenCompanyAsync();
        await FieldsAsync(a, s => s.CreateAsync(Region(), default));

        await Assert.ThrowsAsync<FieldValidationException>(() => OpenRequestAsync(a));
        var project = await OpenRequestAsync(b);

        Assert.Empty(project.CustomValues);
        Assert.Empty(await FieldsAsync(b, s => s.ListAsync(true, default)));
    }

    [Fact]
    public async Task CustomField_SameKeyInBothCompanies_IsAllowed_AndEachKeepsItsOwn()
    {
        var a = await OpenCompanyAsync();
        var b = await OpenCompanyAsync();
        var fieldA = await FieldsAsync(a, s => s.CreateAsync(Region(), default));

        var fieldB = await FieldsAsync(b, s => s.CreateAsync(
            new CreateCustomFieldDto { Key = "bolge", Label = "Bölge kodu", Type = CustomFieldType.Text }, default));

        Assert.NotEqual(fieldA.Id, fieldB.Id);
        Assert.Equal(CustomFieldType.Select, Assert.Single(await FieldsAsync(a, s => s.ListAsync(true, default))).Type);
        Assert.Equal(CustomFieldType.Text, Assert.Single(await FieldsAsync(b, s => s.ListAsync(true, default))).Type);
        await Assert.ThrowsAsync<NotFoundException>(() => FieldsAsync(a, s => s.UpdateAsync(
            fieldB.Id, new UpdateCustomFieldDto { Label = "Değişti", IsActive = false }, default)));
    }

    // ---- Permissions ----

    [Fact]
    public async Task Permissions_TheOtherCompanysUser_CannotBeChanged_NorListed()
    {
        var a = await OpenCompanyAsync();
        var b = await OpenCompanyAsync();

        await Assert.ThrowsAsync<NotFoundException>(() => UsersAsync(a, s => s.UpdateAsync(b.AnalystId, new UpdateUserDto
        {
            FullName = "Değişti", Permissions = [Permission.Approval, Permission.ProjectManagement], IsActive = true,
        }, default)));
        var listA = await UsersAsync(a, s => s.ListAsync(default));
        var analystB = Assert.Single(await UsersAsync(b, s => s.ListAsync(default)), u => u.Id == b.AnalystId);

        Assert.DoesNotContain(listA, u => u.Id == b.AnalystId || u.Id == b.AdminId);
        Assert.Equal([Permission.Analysis], analystB.Permissions);
        Assert.NotEqual("Değişti", analystB.FullName);
    }
}
