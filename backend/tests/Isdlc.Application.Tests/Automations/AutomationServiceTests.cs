using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Tests.Agents;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Automations;

namespace Isdlc.Application.Tests.Automations;

/// <summary>The "Otomasyonlar" menu (docs/automations.md → 5).</summary>
[Collection("Database")]
public class AutomationServiceTests(DatabaseFixture database)
{
    [Fact]
    public async Task List_NewCompany_HasTheCatalogSwitchedOff()
    {
        var company = await AutomationTestCompany.CreateAsync(database);

        var list = await company.WithAsync(s => s.Automations.ListAsync(CancellationToken.None));

        Assert.True(list.AiAvailable);
        Assert.False(list.CanEdit);
        Assert.Equal([AutomationKind.RequestTriage, AutomationKind.MeetingActions], list.Items.Select(i => i.Kind));
        Assert.All(list.Items, i => Assert.False(i.IsEnabled));
    }

    [Fact]
    public async Task List_CompanyAiOff_SaysWhy()
    {
        var company = await AutomationTestCompany.CreateAsync(database, aiOn: false);

        var list = await company.WithAsync(s => s.Automations.ListAsync(CancellationToken.None));

        Assert.False(list.AiAvailable);
        Assert.Contains("şirketiniz için kapalı", list.AiUnavailableReason);
    }

    [Fact]
    public async Task SetEnabled_NotAdmin_Is403()
    {
        var company = await AutomationTestCompany.CreateAsync(database);

        await Assert.ThrowsAsync<ForbiddenException>(() => company.WithAsync(s =>
            s.Automations.SetEnabledAsync(AutomationKind.RequestTriage, true, CancellationToken.None)));
    }

    [Fact]
    public async Task SetEnabled_Admin_SwitchesOnAndOffAndTheRunnerFollows()
    {
        var company = await AutomationTestCompany.CreateAsync(database);
        await company.RequestAsync();

        var on = await company.WithAsync(s => s.Automations.SetEnabledAsync(
            AutomationKind.RequestTriage, true, CancellationToken.None), userId: company.AdminId, isAdmin: true);
        Assert.True(on.IsEnabled);
        await company.WithAsync(s => s.Automations.SetEnabledAsync(
            AutomationKind.RequestTriage, false, CancellationToken.None), userId: company.AdminId, isAdmin: true);
        Assert.Equal(0, await company.WithAsync(s => s.Runner.QueueAsync(CancellationToken.None), asWorker: true));

        await company.WithAsync(s => s.Automations.SetEnabledAsync(
            AutomationKind.RequestTriage, true, CancellationToken.None), userId: company.AdminId, isAdmin: true);
        Assert.Equal(1, await company.WithAsync(s => s.Runner.QueueAsync(CancellationToken.None), asWorker: true));
    }

    [Fact]
    public async Task ListRuns_ShowsTheRunsWithASummaryAndTheMonthCounts()
    {
        var company = await AutomationTestCompany.CreateAsync(database, true, AutomationKind.RequestTriage);
        var request = await company.RequestAsync();
        await company.RunAllAsync(new FakeAgentClient { Triage = new("missing_info", null, null, "Kaç kişi?", "test-model") });

        var runs = await company.WithAsync(s => s.Automations.ListRunsAsync(
            AutomationKind.RequestTriage, new PageRequest(), CancellationToken.None));
        var list = await company.WithAsync(s => s.Automations.ListAsync(CancellationToken.None));

        var run = Assert.Single(runs.Items);
        Assert.Equal((request.Id, "Bir bilgi eksik: Kaç kişi?"), (run.Project.Id, run.Summary));
        var triage = list.Items.Single(i => i.Kind == AutomationKind.RequestTriage);
        Assert.Equal((true, 1), (triage.IsEnabled, triage.MonthRunCount));
        Assert.NotNull(triage.LastRunAt);
    }
}
