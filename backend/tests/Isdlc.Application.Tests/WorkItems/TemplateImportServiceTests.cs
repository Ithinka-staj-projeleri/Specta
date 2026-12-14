using Isdlc.Application.Agents;
using Isdlc.Application.Agents.Dtos;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Tests.Agents;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.WorkItems;
using Isdlc.Domain.Agents;
using Isdlc.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.WorkItems;

/// <summary>
/// Project templates from .eddx diagrams, with the AI service replaced by FakeAgentClient. Ithinka has both AI switches
/// on; Deneme A.Ş. has them off. Contract: docs/work-items.md → "Akış şemasından şablon (.eddx)".
/// </summary>
[Collection("Database")]
public sealed class TemplateImportServiceTests(DatabaseFixture database)
{
    private static readonly byte[] File = EddxSamples.Build(
        new EddxSamples.Page("Home", [new("1", "Doküman Kategorisi", 0)], []),
        EddxSamples.ItSupport());

    private async Task<T> AsAsync<T>(
        Func<ITemplateImportService, Task<T>> action, FakeAgentClient? agent = null, bool isTenantAdmin = true,
        int tenantId = Tenant.IthinkaId)
    {
        var email = tenantId == Tenant.IthinkaId ? TestProjects.Manager : TestTenants.DenemeManager;
        var userId = await TestProjects.UserIdAsync(database, email, tenantId);
        await using var scope = tenantId == Tenant.IthinkaId ? database.CreateScope() : database.CreateScope(tenantId);
        var service = new TemplateImportService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(userId, tenantId, isTenantAdmin),
            agent ?? new FakeAgentClient());
        return await action(service);
    }

    private static Task<TemplateDraftDto> Draft(ITemplateImportService s, int page = 2, string name = "ISDLC.eddx") =>
        s.DraftAsync(new MemoryStream(File), name, File.Length, page, default);

    [Fact]
    public async Task ListPages_GivesEveryPageWithItsStepCount()
    {
        var pages = await AsAsync(s => s.ListPagesAsync(new MemoryStream(File), "ISDLC.eddx", File.Length, default));

        Assert.Equal([(1, "Home", 0), (2, "11 - IT DESTEK", 8)], pages.Select(p => (p.Number, p.Name, p.StepCount)));
    }

    [Fact]
    public async Task Draft_AiGroups_MilestonesAndApprovalsFromTheModel_StepsFromTheFile()
    {
        var agent = new FakeAgentClient
        {
            TemplateGroup = new TemplateGroupResult(
                [new TemplateAgentMilestone("a", "Bildirim", null), new TemplateAgentMilestone("b", "Çözüm", null)],
                [
                    new TemplateGroupAssignment("w1", "a", false),
                    new TemplateGroupAssignment("w2", "a", false),
                    new TemplateGroupAssignment("w3", "b", false),
                    new TemplateGroupAssignment("w4", "b", false),
                    new TemplateGroupAssignment("w5", "b", true),
                    new TemplateGroupAssignment("w6", "b", false),
                ],
                [],
                "test-model"),
        };

        var usagesBefore = await TemplateUsagesAsync();

        var draft = await AsAsync(s => Draft(s), agent);

        Assert.Equal("IT DESTEK", draft.Name);
        Assert.Equal(["Bildirim", "Çözüm"], draft.Content.Milestones.Select(m => m.Name));
        Assert.Equal(6, draft.Content.WorkItems.Count);
        Assert.Equal(6, draft.Content.Links.Count);
        Assert.All(draft.Content.WorkItems, w => Assert.NotNull(w.MilestoneKey));
        Assert.Equal("test-model", draft.ModelName);

        // Only titles go to the model, in the flow's order.
        var sent = agent.LastTemplateGroupRequest!;
        Assert.Equal("IT DESTEK", sent.FlowName);
        Assert.Equal("Kullanıcı sorun bildirir", sent.Items[0].Title);
        Assert.True(sent.Items[2].IsDecision);

        // The call is written to the company's usage like any template draft.
        Assert.Equal(usagesBefore + 1, await TemplateUsagesAsync());
    }

    private async Task<int> TemplateUsagesAsync()
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        return await db.AiUsages.CountAsync(u => u.Assistant == AiAssistant.TemplateDraft);
    }

    [Fact]
    public async Task Draft_CompanyAiOff_StepsWithoutMilestonesAndTheModelIsNotCalled()
    {
        var agent = new FakeAgentClient();

        var draft = await AsAsync(s => Draft(s), agent, tenantId: database.DenemeId);

        Assert.Equal(6, draft.Content.WorkItems.Count);
        Assert.Empty(draft.Content.Milestones);
        Assert.Null(agent.LastTemplateGroupRequest);
        Assert.Contains(draft.Warnings, w => w.Contains("aşamalara ayrılmadan", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Draft_ServiceNotConfigured_StepsWithoutMilestones()
    {
        var draft = await AsAsync(s => Draft(s), new FakeAgentClient { IsConfigured = false });

        Assert.Empty(draft.Content.Milestones);
        Assert.Contains(TemplateImportService.NotGroupedMessage, draft.Warnings);
    }

    [Fact]
    public async Task Draft_ServiceFails_FlowIsStillDrafted()
    {
        var agent = new FakeAgentClient { Failure = new ServiceUnavailableException("Servis meşgul.") };

        var draft = await AsAsync(s => Draft(s), agent);

        Assert.Equal(6, draft.Content.WorkItems.Count);
        Assert.Contains(draft.Warnings, w => w.StartsWith("Servis meşgul.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Draft_NotAdmin_Forbidden() =>
        await Assert.ThrowsAsync<ForbiddenException>(() => AsAsync(s => Draft(s), isTenantAdmin: false));

    [Theory]
    [InlineData("akış.vsdx", TemplateImportService.WrongTypeMessage)]
    [InlineData("akış.docx", TemplateImportService.WrongTypeMessage)]
    public async Task Draft_OtherFileType_Refused(string name, string message)
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => AsAsync(s => Draft(s, name: name)));
        Assert.Equal(message, error.Message);
    }

    [Fact]
    public async Task Draft_MissingPage_Refused()
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => AsAsync(s => Draft(s, page: 9)));
        Assert.Equal(TemplateImportService.NoSuchPageMessage, error.Message);
    }

    [Fact]
    public async Task Draft_CoverPage_RefusedAsNoFlow()
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => AsAsync(s => Draft(s, page: 1)));
        Assert.Equal(EddxTemplateRules.NoFlowMessage, error.Message);
    }
}
