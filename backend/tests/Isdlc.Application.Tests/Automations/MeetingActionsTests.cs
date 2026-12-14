using Isdlc.Application.Agents;
using Isdlc.Application.Automations;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Tests.Agents;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Agents;
using Isdlc.Domain.Automations;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Tests.Automations;

/// <summary>"Tutanaktan karar ve aksiyon önerisi" on a real database (docs/automations.md → 4.2).</summary>
[Collection("Database")]
public class MeetingActionsTests(DatabaseFixture database)
{
    private static FakeAgentClient Agent() => new()
    {
        Result = new MeetingAgentResult(
            "Teslimat ekranı konuşuldu.",
            [
                new MeetingAgentItem("Action", "Raporu hazırla", "Haftalık rapor", "Ali Veli", new DateOnly(2026, 12, 12),
                    "Ali raporu cumaya hazırlayacak.", []),
                new MeetingAgentItem("Decision", "Kapsam onaylandı", null, "Ali Veli", new DateOnly(2026, 12, 30),
                    "Yeni ekranın kapsamı onaylandı.", []),
                new MeetingAgentItem("Story", "Geçersiz tür", null, null, null, "x", []),
            ],
            0,
            "test-model"),
    };

    private async Task<(AutomationTestCompany Company, int ProjectId, int MeetingId)> MeetingAsync(
        string? summary = "Ali raporu cumaya hazırlayacak. Yeni ekranın kapsamı onaylandı.")
    {
        var company = await AutomationTestCompany.CreateAsync(database, true, AutomationKind.MeetingActions);
        var project = await company.RequestAsync(ProjectStatus.Active);
        var meeting = await company.MeetingAsync(project.Id, summary);
        return (company, project.Id, meeting.Id);
    }

    [Fact]
    public async Task Run_MinutesWithoutOpenIssues_SuggestsAndTellsTheRecorder()
    {
        var (company, projectId, meetingId) = await MeetingAsync();
        var agent = Agent();
        var notifications = new RecordingNotificationService();

        await company.RunAllAsync(agent, notifications);

        Assert.StartsWith("Gündem:\n- Teslimat ekranı\n\nÖzet / notlar:\nAli raporu cumaya", agent.LastRequest!.Notes);
        var card = await company.WithAsync(s => s.Meetings.GetAsync(projectId, meetingId, CancellationToken.None));
        Assert.NotNull(card);
        Assert.Equal(AutomationRunStatus.Done, card.Status);
        Assert.Equal([OpenIssueType.Action, OpenIssueType.Decision], card.Items.Select(i => i.Type)); // invalid type dropped
        Assert.Equal("Ali Veli", card.Items[0].Owner!.Name); // a participant outside the system
        Assert.Null(card.Items[1].Owner); // a decision has no owner until it is added
        Assert.Null(card.Items[1].DueDate);

        var notification = Assert.Single(notifications.Sent);
        Assert.Equal([company.RequesterId], notification.UserIds.Distinct());
        var usage = await company.WithAsync(s => s.Db.AiUsages.AsNoTracking().SingleAsync());
        Assert.Equal((AiAssistant.MeetingActions, projectId), (usage.Assistant, usage.ProjectId));
    }

    [Fact]
    public async Task Queue_MinutesWithOpenIssuesOrNoText_AreLeftAlone()
    {
        var company = await AutomationTestCompany.CreateAsync(database, true, AutomationKind.MeetingActions);
        var project = await company.RequestAsync(ProjectStatus.Active);
        await company.MeetingAsync(project.Id, summary: null);
        var withIssue = await company.MeetingAsync(project.Id);
        await company.WithAsync(async s =>
        {
            s.Db.OpenIssues.Add(new OpenIssue
            {
                ProjectId = project.Id, Code = "AK-001", Type = OpenIssueType.Action, Title = "Var",
                OwnerName = "Ali Veli", SourceMeetingId = withIssue.Id,
            });
            await s.Db.SaveChangesAsync(CancellationToken.None);
        });

        Assert.Equal(0, await company.WithAsync(s => s.Runner.QueueAsync(CancellationToken.None), asWorker: true));
    }

    [Fact]
    public async Task AddItem_SavesTheOpenIssueOnTheMinutes()
    {
        var (company, projectId, meetingId) = await MeetingAsync();
        await company.RunAllAsync(Agent());

        await company.WithAsync(s => s.Meetings.AddItemAsync(projectId, meetingId, 0, CancellationToken.None),
            userId: company.AssigneeId);
        var card = await company.WithAsync(s => s.Meetings.AddItemAsync(projectId, meetingId, 1, CancellationToken.None),
            userId: company.AssigneeId);

        var issues = await company.WithAsync(s => s.Db.OpenIssues.AsNoTracking()
            .Where(x => x.SourceMeetingId == meetingId).OrderBy(x => x.Id).ToListAsync());
        Assert.Equal(2, issues.Count);
        Assert.Equal(
            (OpenIssueType.Action, OpenIssueStatus.Open, (int?)null, "Ali Veli", new DateOnly(2026, 12, 12)),
            (issues[0].Type, issues[0].Status, issues[0].OwnerUserId, issues[0].OwnerName, issues[0].DueDate!.Value));
        Assert.Equal(
            (OpenIssueType.Decision, OpenIssueStatus.Closed, (int?)company.AssigneeId, new DateOnly(2026, 12, 9)),
            (issues[1].Type, issues[1].Status, issues[1].OwnerUserId, issues[1].DueDate!.Value));
        Assert.Null(card); // nothing left to decide
        await Assert.ThrowsAsync<NotFoundException>(() =>
            company.WithAsync(s => s.Meetings.AddItemAsync(projectId, meetingId, 0, CancellationToken.None)));
    }

    [Fact]
    public async Task DismissItem_LeavesItOutAndCannotBeAddedAfter()
    {
        var (company, projectId, meetingId) = await MeetingAsync();
        await company.RunAllAsync(Agent());

        var card = await company.WithAsync(s => s.Meetings.DismissItemAsync(projectId, meetingId, 0, CancellationToken.None));

        Assert.Equal(MeetingActionState.Dismissed, card!.Items[0].State);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            company.WithAsync(s => s.Meetings.AddItemAsync(projectId, meetingId, 0, CancellationToken.None)));
        await company.WithAsync(s => s.Meetings.DismissAsync(projectId, meetingId, CancellationToken.None));
        Assert.Null(await company.WithAsync(s => s.Meetings.GetAsync(projectId, meetingId, CancellationToken.None)));
        Assert.False(await company.WithAsync(s => s.Db.OpenIssues.AnyAsync(x => x.SourceMeetingId == meetingId)));
    }

    [Fact]
    public async Task Run_OpenIssuesAddedBeforeTheRun_IsDoneWithoutCallingTheService()
    {
        var (company, projectId, meetingId) = await MeetingAsync();
        await company.WithAsync(s => s.Runner.QueueAsync(CancellationToken.None), asWorker: true);
        await company.WithAsync(async s =>
        {
            s.Db.OpenIssues.Add(new OpenIssue
            {
                ProjectId = projectId, Code = "AK-001", Type = OpenIssueType.Action, Title = "Elle eklendi",
                OwnerName = "Ali Veli", SourceMeetingId = meetingId,
            });
            await s.Db.SaveChangesAsync(CancellationToken.None);
        });
        var agent = Agent();

        await company.RunAllAsync(agent);

        Assert.False(agent.WasCalled);
        Assert.Null(await company.WithAsync(s => s.Meetings.GetAsync(projectId, meetingId, CancellationToken.None)));
    }
}
