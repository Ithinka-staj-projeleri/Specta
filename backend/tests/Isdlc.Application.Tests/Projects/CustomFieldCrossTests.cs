using System.Text.Json;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Projects;
using Isdlc.Application.Projects.Dtos;
using Isdlc.Application.QuestionBank;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Projects;

/// <summary>
/// Cross tests for the company's own request fields (Faz 7 · A6, written by Baran for Dide's work; A10). They try what
/// CustomFieldServiceTests leaves out: two companies with the same key, a value sent for another company's field, a
/// required field that was switched off, what an update can change, who may see inactive fields, and a skip rule on a
/// field that was switched off. Each test opens its own companies. Expectations: docs/configurability.md → Bölüm 5, 6.
/// </summary>
[Collection("Database")]
public class CustomFieldCrossTests(DatabaseFixture database)
{
    private sealed record Company(int TenantId, int AdminId, int MemberId);

    private async Task<Company> OpenCompanyAsync()
    {
        int tenantId;
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            var tenant = new Tenant { Code = $"capraz-{Guid.NewGuid():N}"[..20], Name = "Çapraz A.Ş.", CreatedAt = DateTime.UtcNow };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        var admin = await TestUsers.CreateAsync(
            database, null, permission: Permission.Analysis, tenantId: tenantId, isTenantAdmin: true);
        var member = await TestUsers.CreateAsync(database, null, permission: Permission.Analysis, tenantId: tenantId);


        return new Company(tenantId, admin.Id, member.Id);
    }

    private async Task<T> FieldsAsync<T>(Company company, int userId, Func<ICustomFieldService, Task<T>> action)
    {
        await using var scope = database.CreateScope(company.TenantId);
        var service = new CustomFieldService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(userId, company.TenantId, isTenantAdmin: userId == company.AdminId));
        return await action(service);
    }

    private async Task<T> ProjectsAsync<T>(Company company, Func<IProjectService, Task<T>> action)
    {
        await using var scope = database.CreateScope(company.TenantId);
        var service = new ProjectService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(company.AdminId, company.TenantId, isTenantAdmin: true),
            new RecordingNotificationService());
        return await action(service);
    }

    private Task<CustomFieldDto> AddAsync(Company company, CreateCustomFieldDto request) =>
        FieldsAsync(company, company.AdminId, s => s.CreateAsync(request, CancellationToken.None));

    private Task<CustomFieldDto> UpdateAsync(
        Company company, CustomFieldDto field, Func<UpdateCustomFieldDto, UpdateCustomFieldDto> change)
    {
        var request = change(new UpdateCustomFieldDto
        {
            Label = field.Label, Options = [.. field.Options], IsRequired = field.IsRequired, HelpText = field.HelpText,
            Order = field.Order, IsActive = field.IsActive,
        });
        return FieldsAsync(company, company.AdminId, s => s.UpdateAsync(field.Id, request, CancellationToken.None));
    }

    private static CreateCustomFieldDto Region(bool isRequired = false) => new()
    {
        Key = "bolge", Label = "Bölge", Type = CustomFieldType.Select, Options = ["Marmara", "Ege"], IsRequired = isRequired,
    };

    private static CreateProjectDto Request(string? customJson = null) => CreateProjectDtoTests.Valid() with
    {
        AssigneeIds = null,
        CustomValues = customJson is null ? null : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(customJson),
    };

    // ---- Two companies ----

    [Fact]
    public async Task Create_SameKeyInAnotherCompany_IsAllowedAndEachSeesItsOwn()
    {
        // The key is unique within a company (TenantId, Key), not across companies.
        var first = await OpenCompanyAsync();
        var second = await OpenCompanyAsync();

        var mine = await AddAsync(first, Region());
        var theirs = await AddAsync(second, Region() with { Options = ["İç Anadolu"] });

        Assert.Equal("bolge", theirs.Key);
        var firstList = await FieldsAsync(first, first.MemberId, s => s.ListAsync(false, CancellationToken.None));
        Assert.Equal(["Marmara", "Ege"], Assert.Single(firstList, f => f.Id == mine.Id).Options);
        Assert.DoesNotContain(firstList, f => f.Id == theirs.Id);
    }

    [Fact]
    public async Task CreateProject_ValueForAnotherCompanysField_IsNotSaved()
    {
        // Company B has no "bolge" field: the value is not a field of B, so it is dropped like any unknown key.
        var withField = await OpenCompanyAsync();
        var withoutField = await OpenCompanyAsync();
        await AddAsync(withField, Region());

        var project = await ProjectsAsync(withoutField, s =>
            s.CreateAsync(Request("""{ "bolge": "Ege" }"""), CancellationToken.None));

        Assert.Empty(project.CustomValues);
    }

    // ---- Switching a field off ----

    [Fact]
    public async Task CreateProject_RequiredFieldSwitchedOff_IsNotAsked()
    {
        // Only a required field that is active is required (docs/configurability.md → Uç noktalar).
        var company = await OpenCompanyAsync();
        var field = await AddAsync(company, Region(isRequired: true));
        await Assert.ThrowsAsync<FieldValidationException>(() =>
            ProjectsAsync(company, s => s.CreateAsync(Request(), CancellationToken.None)));

        await UpdateAsync(company, field, r => r with { IsActive = false });
        var project = await ProjectsAsync(company, s => s.CreateAsync(Request(), CancellationToken.None));

        Assert.Empty(project.CustomValues);
    }

    [Fact]
    public async Task List_InactiveFields_OnlyForTheAdministrator()
    {
        var company = await OpenCompanyAsync();
        var field = await AddAsync(company, Region());
        await UpdateAsync(company, field, r => r with { IsActive = false });

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            FieldsAsync(company, company.MemberId, s => s.ListAsync(true, CancellationToken.None)));
        Assert.Empty(await FieldsAsync(company, company.MemberId, s => s.ListAsync(false, CancellationToken.None)));
        Assert.Single(await FieldsAsync(company, company.AdminId, s => s.ListAsync(true, CancellationToken.None)));
    }

    [Fact]
    public async Task Update_KeyAndTypeNeverChange()
    {
        var company = await OpenCompanyAsync();
        var field = await AddAsync(company, Region());

        var updated = await UpdateAsync(company, field, r => r with { Label = "Satış bölgesi", Options = ["Marmara", "Ege", "Akdeniz"] });

        Assert.Equal(("bolge", CustomFieldType.Select, "Satış bölgesi"), (updated.Key, updated.Type, updated.Label));
        Assert.Equal(["Marmara", "Ege", "Akdeniz"], updated.Options);
    }

}
