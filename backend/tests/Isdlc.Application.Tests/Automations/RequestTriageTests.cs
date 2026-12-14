using Isdlc.Application.Automations;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Tests.Agents;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Agents;
using Isdlc.Domain.Automations;
using Isdlc.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Tests.Automations;

/// <summary>
/// "Talep ön değerlendirmesi" on a real database (docs/automations.md → 4.1): which requests are queued, what a run writes
/// and who is told, and what people do with the card.
/// </summary>
[Collection("Database")]
public class RequestTriageTests(DatabaseFixture database)
{
    private Task<AutomationTestCompany> CompanyAsync(bool aiOn = true, bool enabled = true) =>
        enabled
            ? AutomationTestCompany.CreateAsync(database, aiOn, AutomationKind.RequestTriage)
            : AutomationTestCompany.CreateAsync(database, aiOn);

    private static FakeAgentClient Answer(string outcome, string? type, string? duplicateOf, string? message) =>
        new() { Triage = new(outcome, type, duplicateOf, message, "test-model") };

    [Fact]
    public async Task Queue_NewRequestUnderReview_IsQueuedOnce()
    {
        var company = await CompanyAsync();
        var request = await company.RequestAsync();
        await company.RequestAsync(ProjectStatus.Active);
        await company.RequestAsync(createdAt: DateTime.UtcNow.AddDays(-2));

        var first = await company.WithAsync(s => s.Runner.QueueAsync(CancellationToken.None), asWorker: true);
        var second = await company.WithAsync(s => s.Runner.QueueAsync(CancellationToken.None), asWorker: true);

        Assert.Equal(1, first);
        Assert.Equal(0, second);
        var pending = Assert.Single(await company.WithAsync(s => s.Runner.ListPendingAsync(10, CancellationToken.None)));
        Assert.Equal((AutomationKind.RequestTriage, company.RequesterId), (pending.Kind, pending.ActAsUserId));
        Assert.Equal(request.Id, (await company.RunOfAsync(AutomationKind.RequestTriage, request.Id)).ProjectId);
    }

    [Theory]
    [InlineData(false, true)] // company AI off
    [InlineData(true, false)] // automation not switched on
    public async Task Queue_AiOffOrAutomationOff_QueuesNothing(bool aiOn, bool enabled)
    {
        var company = await CompanyAsync(aiOn, enabled);
        await company.RequestAsync();

        Assert.Equal(0, await company.WithAsync(s => s.Runner.QueueAsync(CancellationToken.None), asWorker: true));
    }

    [Fact]
    public async Task Run_Duplicate_PointsAtTheOtherRequestAndTellsTheRequesterAndAssignees()
    {
        var company = await CompanyAsync();
        var other = await company.RequestAsync(ProjectStatus.Active, name: "Teslimat fotoğrafı");
        await company.RequestAsync(ProjectStatus.Rejected, name: "Reddedilen talep");
        var request = await company.RequestAsync(name: "Şoför teslimat ekranı");
        var agent = Answer("duplicate", "Feature", other.Code, "İkisi de teslimatta fotoğraf istiyor.");
        var notifications = new RecordingNotificationService();

        await company.RunAllAsync(agent, notifications);

        var sent = agent.LastTriageRequest!;
        Assert.Equal((request.Code, "Unsure"), (sent.Request.Code, sent.Request.Type));
        var only = Assert.Single(sent.Others); // not itself, not the rejected one
        Assert.Equal((other.Code, "Teslimat fotoğrafı", "Active"), (only.Code, only.Name, only.Status));

        var card = await company.WithAsync(s => s.Triage.GetAsync(request.Id, CancellationToken.None));
        Assert.NotNull(card);
        Assert.Equal((AutomationRunStatus.Done, RequestTriageOutcome.Duplicate), (card.Status, card.Outcome));
        Assert.Equal(other.Id, card.DuplicateOf!.Id);
        Assert.Equal(RequestType.Feature, card.SuggestedType);
        Assert.Equal("İkisi de teslimatta fotoğraf istiyor.", card.Message);

        var notification = Assert.Single(notifications.Sent);
        Assert.Contains(company.RequesterId, notification.UserIds);
        Assert.Contains(company.AssigneeId, notification.UserIds);
        Assert.Contains($"{other.Code} · Teslimat fotoğrafı talebiyle aynı işi", notification.Message);

        var usage = await company.WithAsync(s => s.Db.AiUsages.AsNoTracking().SingleAsync());
        Assert.Equal((AiAssistant.RequestTriage, request.Id, company.RequesterId), (usage.Assistant, usage.ProjectId, usage.UserId));
    }

    [Fact]
    public async Task Run_MissingInfo_AsksTheQuestion()
    {
        var company = await CompanyAsync();
        var request = await company.RequestAsync();
        var notifications = new RecordingNotificationService();

        await company.RunAllAsync(Answer("missing_info", null, null, "Kaç şoför kullanacak?"), notifications);

        var card = await company.WithAsync(s => s.Triage.GetAsync(request.Id, CancellationToken.None));
        Assert.Equal((RequestTriageOutcome.MissingInfo, "Kaç şoför kullanacak?"), (card!.Outcome, card.Message));
        Assert.EndsWith("Asistan talep için bir bilgi istiyor: Kaç şoför kullanacak?", Assert.Single(notifications.Sent).Message);
    }

    [Fact]
    public async Task Run_ReadyWithNothingToSay_ShowsNoCardAndTellsNobody()
    {
        var company = await CompanyAsync();
        var request = await company.RequestAsync(type: RequestType.Bug);
        var notifications = new RecordingNotificationService();

        await company.RunAllAsync(Answer("ready", "Bug", null, "Talep hazır."), notifications);

        Assert.Equal(AutomationRunStatus.Done, (await company.RunOfAsync(AutomationKind.RequestTriage, request.Id)).Status);
        Assert.Null(await company.WithAsync(s => s.Triage.GetAsync(request.Id, CancellationToken.None)));
        Assert.Empty(notifications.Sent);
    }

    [Fact]
    public async Task Run_DuplicateOfARequestNotSent_BecomesReadyAndShowsNothing()
    {
        var company = await CompanyAsync();
        var request = await company.RequestAsync();

        await company.RunAllAsync(Answer("duplicate", null, "999999", "Aynısı."));

        var result = AutomationRules.Read<RequestTriageResult>(
            (await company.RunOfAsync(AutomationKind.RequestTriage, request.Id)).Result);
        Assert.Equal(new RequestTriageResult(RequestTriageOutcome.Ready, null, null, null), result);
    }

    [Fact]
    public async Task ApplyType_SavesTheTypeAsThePersonAndClosesTheCard()
    {
        var company = await CompanyAsync();
        var request = await company.RequestAsync();
        await company.RunAllAsync(Answer("ready", "Bug", null, "Hata bildiriliyor."));

        await company.WithAsync(s => s.Triage.ApplyTypeAsync(request.Id, CancellationToken.None), userId: company.AssigneeId);

        var type = await company.WithAsync(s => s.Db.Projects.Where(p => p.Id == request.Id).Select(p => p.Type).SingleAsync());
        Assert.Equal(RequestType.Bug, type);
        var run = await company.RunOfAsync(AutomationKind.RequestTriage, request.Id);
        Assert.Equal((AutomationRunResolution.Applied, company.AssigneeId), (run.Resolution, run.ResolvedById));
        Assert.Null(await company.WithAsync(s => s.Triage.GetAsync(request.Id, CancellationToken.None)));
    }

    [Fact]
    public async Task Dismiss_ClosesTheCardAndChangesNothing()
    {
        var company = await CompanyAsync();
        var request = await company.RequestAsync();
        await company.RunAllAsync(Answer("ready", "Feature", null, "Özellik."));

        await company.WithAsync(s => s.Triage.DismissAsync(request.Id, CancellationToken.None));

        Assert.Null(await company.WithAsync(s => s.Triage.GetAsync(request.Id, CancellationToken.None)));
        var type = await company.WithAsync(s => s.Db.Projects.Where(p => p.Id == request.Id).Select(p => p.Type).SingleAsync());
        Assert.Equal(RequestType.Unsure, type);
        await Assert.ThrowsAsync<NotFoundException>(() =>
            company.WithAsync(s => s.Triage.DismissAsync(request.Id, CancellationToken.None)));
    }

    [Fact]
    public async Task Run_ServiceDown_TriesThreeTimesThenFailsAndRetryStartsAgain()
    {
        var company = await CompanyAsync();
        var request = await company.RequestAsync();
        var down = new FakeAgentClient { Failure = new ServiceUnavailableException("Yapay zekâ servisine ulaşılamadı.") };

        for (var i = 0; i < AutomationRules.MaxAttempts; i++)
        {
            await company.RunAllAsync(down);
        }

        var failed = await company.WithAsync(s => s.Triage.GetAsync(request.Id, CancellationToken.None));
        Assert.Equal(AutomationRunStatus.Failed, failed!.Status);
        Assert.Equal("Yapay zekâ servisine ulaşılamadı.", failed.LastError);
        Assert.True(failed.CanRetry);
        Assert.Empty(await company.WithAsync(s => s.Runner.ListPendingAsync(10, CancellationToken.None)));

        var retried = await company.WithAsync(s => s.Triage.RetryAsync(request.Id, CancellationToken.None));
        Assert.Equal(AutomationRunStatus.Pending, retried!.Status);
        await company.RunAllAsync(Answer("missing_info", null, null, "Ne zaman?"));
        Assert.Equal(AutomationRunStatus.Done, (await company.RunOfAsync(AutomationKind.RequestTriage, request.Id)).Status);
    }

    [Fact]
    public async Task Run_RequestDecidedBeforeTheRun_IsDoneWithoutCallingTheService()
    {
        var company = await CompanyAsync();
        var request = await company.RequestAsync();
        await company.WithAsync(s => s.Runner.QueueAsync(CancellationToken.None), asWorker: true);
        await company.WithAsync(s => s.Db.Projects.Where(p => p.Id == request.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, ProjectStatus.Planned)));
        var agent = new FakeAgentClient();

        await company.RunAllAsync(agent);

        Assert.False(agent.WasCalled);
        Assert.Equal(AutomationRunStatus.Done, (await company.RunOfAsync(AutomationKind.RequestTriage, request.Id)).Status);
        Assert.Null(await company.WithAsync(s => s.Triage.GetAsync(request.Id, CancellationToken.None)));
    }

    [Fact]
    public async Task Get_RequestOfAnotherCompany_Is404()
    {
        var company = await CompanyAsync();
        var other = await CompanyAsync();
        var request = await other.RequestAsync();

        await Assert.ThrowsAsync<NotFoundException>(() =>
            company.WithAsync(s => s.Triage.GetAsync(request.Id, CancellationToken.None)));
    }
}
