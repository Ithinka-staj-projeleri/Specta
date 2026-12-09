using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Risks;
using Isdlc.Application.Risks.Dtos;
using Isdlc.Application.Tests.Common;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Risks;

/// <summary>
/// The company's risk categories. Categories belong to the company, so every category here gets a name no other test uses.
/// </summary>
[Collection("Database")]
public class RiskCategoryServiceTests(DatabaseFixture database)
{
    private async Task<T> AsAsync<T>(string email, bool isTenantAdmin, Func<IRiskCategoryService, Task<T>> action)
    {
        var userId = await TestProjects.UserIdAsync(database, email);
        await using var scope = database.CreateScope();
        return await action(new RiskCategoryService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(userId, isTenantAdmin: isTenantAdmin)));
    }

    public static string UniqueName() => $"Kategori {Guid.NewGuid():N}"[..30];

    [Fact]
    public async Task Create_NotAnAdministrator_IsForbidden()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => AsAsync(TestProjects.Developer, false,
            s => s.CreateAsync(new CreateRiskCategoryDto { Name = UniqueName() }, CancellationToken.None)));
    }

    [Fact]
    public async Task Create_NameTaken_IsAConflict()
    {
        var name = UniqueName();
        await AsAsync(TestProjects.Manager, true,
            s => s.CreateAsync(new CreateRiskCategoryDto { Name = name }, CancellationToken.None));

        var error = await Assert.ThrowsAsync<ConflictException>(() => AsAsync(TestProjects.Manager, true,
            s => s.CreateAsync(new CreateRiskCategoryDto { Name = $" {name} " }, CancellationToken.None)));
        Assert.Equal(RiskCategoryService.NameTaken, error.Message);
    }

    [Fact]
    public async Task Create_BlankName_IsAFieldError()
    {
        var error = await Assert.ThrowsAsync<FieldValidationException>(() => AsAsync(TestProjects.Manager, true,
            s => s.CreateAsync(new CreateRiskCategoryDto { Name = "   " }, CancellationToken.None)));
        Assert.Contains("name", error.Errors.Keys);
    }

    [Fact]
    public async Task Update_Inactive_IsLeftOutOfTheActiveList()
    {
        var created = await AsAsync(TestProjects.Manager, true,
            s => s.CreateAsync(new CreateRiskCategoryDto { Name = UniqueName() }, CancellationToken.None));

        await AsAsync(TestProjects.Manager, true, s => s.UpdateAsync(created.Id,
            new UpdateRiskCategoryDto { Name = created.Name, IsActive = false }, CancellationToken.None));

        var active = await AsAsync(TestProjects.Developer, false, s => s.ListAsync(true, CancellationToken.None));
        var all = await AsAsync(TestProjects.Developer, false, s => s.ListAsync(false, CancellationToken.None));
        Assert.DoesNotContain(active, t => t.Id == created.Id);
        Assert.Contains(all, t => t.Id == created.Id && !t.IsActive);
    }
}
