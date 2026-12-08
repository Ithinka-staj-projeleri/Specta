using Isdlc.Application.QuestionBank;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.QuestionBank;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.QuestionBank;

/// <summary>
/// The three empty question set types of every company (Faz 8 · B6-1): what the startup gives a company opened before B6
/// and what TenantService gives a new one. Contract: docs/question-bank-api.md → B6-1.
/// </summary>
[Collection("Database")]
public class QuestionSetDefaultsTests(DatabaseFixture database)
{
    private async Task<int> CreateBareTenantAsync()
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
        var tenant = new Tenant
        {
            Code = $"bos-{Guid.NewGuid():N}"[..20], Name = "Boş A.Ş.", IsActive = true, CreatedAt = DateTime.UtcNow,
        };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();
        return tenant.Id;
    }

    private async Task<int> AddMissingAsync(int tenantId)
    {
        await using var scope = database.CreateScope(tenantId);
        var added = await scope.ServiceProvider.GetRequiredService<IQuestionSetDefaults>().AddMissingAsync(default);
        await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().SaveChangesAsync();
        return added;
    }

    [Fact]
    public async Task AddMissing_CompanyWithoutSets_AddsTheThreeWithOptionsAndBandsButNoQuestions()
    {
        var tenantId = await CreateBareTenantAsync();

        Assert.Equal(3, await AddMissingAsync(tenantId));

        await using var scope = database.CreateScope(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
        var sets = await db.QuestionSets.Include(s => s.Options).Include(s => s.Questions).ToDictionaryAsync(s => s.Code);

        Assert.Equal(["internal-approval", "request-analysis", "risk-analysis"], sets.Keys.Order());
        Assert.All(sets.Values, s => Assert.Empty(s.Questions));
        // The company's own sets: the startup sync of the seed files never follows them.
        Assert.All(sets.Values, s => Assert.Null(s.TemplateCode));

        Assert.NotNull(sets["risk-analysis"].Bands);

        // Shared options keep their meanings: the summaries and results read them.
        Assert.Equal(
            [OptionMeaning.Negative, OptionMeaning.Open, OptionMeaning.Complete, OptionMeaning.NotApplicable],
            sets["risk-analysis"].Options.OrderBy(o => o.Order).Select(o => o.Meaning!.Value));
        Assert.Equal(2, sets["risk-analysis"].Options.Count(o => o.IsScored));
        Assert.Equal(4, sets["request-analysis"].Options.Count);
        Assert.Equal(4, sets["internal-approval"].Options.Count);
    }

    [Fact]
    public async Task AddMissing_SecondTime_AddsNothing()
    {
        var tenantId = await CreateBareTenantAsync();
        await AddMissingAsync(tenantId);

        Assert.Equal(0, await AddMissingAsync(tenantId));
    }

    [Fact]
    public async Task AddMissing_Ithinka_HasAllFromItsSeed_AddsNothing()
    {
        await using var scope = database.CreateScope();

        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<IQuestionSetDefaults>().AddMissingAsync(default));
    }

    [Fact]
    public async Task Startup_CompanyOpenedBeforeB6_HasTheThreeSets()
    {
        // The fixture opened the inactive company before its second startup, with no sets of its own.
        await using var scope = database.CreateScope(database.InactiveTenantId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();

        Assert.Equal(3, await db.QuestionSets.CountAsync());
        Assert.Equal(0, await db.Questions.CountAsync());
    }
}
