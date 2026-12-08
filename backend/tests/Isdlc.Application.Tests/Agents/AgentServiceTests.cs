using Isdlc.Application.Agents;
using Isdlc.Application.Agents.Dtos;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Domain.Meetings;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Agents;

/// <summary>
/// The .NET side of the meeting assistant, with the AI service replaced by FakeAgentClient (no model is called).
/// Expectations: docs/open-issues-meetings-api.md → "Yapay zekâ önerileri" and docs/ai-vision.md.
/// Cross test (PLANNING.md): Dide → Erva's modules.
/// </summary>
[Collection("Database")]
public class AgentServiceTests(DatabaseFixture database)
{
    private static readonly DateOnly MeetingDate = new(2026, 11, 5);

    private static SuggestMeetingItemsDto Notes(string notes = "Ekran taslaklarını Can Öztürk hazırlayacak.") =>
        new() { MeetingDate = MeetingDate, Notes = notes };

    private async Task<T> AsAsync<T>(string? email, FakeAgentClient agent, Func<IAgentService, Task<T>> action)
    {
        var userId = email is null ? (int?)null : await TestProjects.UserIdAsync(database, email);
        await using var scope = database.CreateScope();
        var service = new AgentService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(userId), agent);
        return await action(service);
    }

    private Task<MeetingSuggestionsDto> SuggestAsync(FakeAgentClient agent, int projectId, SuggestMeetingItemsDto? request = null) =>
        AsAsync(TestProjects.Analyst, agent, s => s.SuggestMeetingItemsAsync(projectId, request ?? Notes(), CancellationToken.None));

    private static FakeAgentClient Answering(params MeetingAgentItem[] items) =>
        new() { Result = new MeetingAgentResult("ERP ve raporlar konuşuldu.", items, 0, "gemini-test") };

    private static MeetingAgentItem Item(
        string type, string title, string? ownerName = null, DateOnly? dueDate = null, params string[] warnings) =>
        new(type, title, null, ownerName, dueDate, $"Dayanak: {title}", warnings);

    // ---- Status ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GetStatus_FollowsTheService(bool available)
    {
        var status = await AsAsync(TestProjects.Sales, new FakeAgentClient { IsAvailable = available },
            s => s.GetStatusAsync(CancellationToken.None));

        Assert.Equal(available, status.MeetingAssistantEnabled);
        Assert.Equal(available, status.RiskAssistantEnabled);
    }

    // ---- Checks before the AI service is called ----

    [Fact]
    public async Task Suggest_NotSignedIn_ThrowsForbiddenAndDoesNotCallTheService()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var agent = Answering();

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            AsAsync(null, agent, s => s.SuggestMeetingItemsAsync(projectId, Notes(), CancellationToken.None)));

        Assert.Null(agent.LastRequest);
    }

    [Fact]
    public async Task Suggest_ProjectMissing_ThrowsNotFoundAndDoesNotCallTheService()
    {
        var agent = Answering();

        await Assert.ThrowsAsync<NotFoundException>(() => SuggestAsync(agent, int.MaxValue));

        Assert.Null(agent.LastRequest);
    }

    [Fact]
    public async Task Suggest_ProjectNotActive_ThrowsConflictAndDoesNotCallTheService()
    {
        var projectId = await TestProjects.CreateAsync(database, ProjectStatus.Closed);
        var agent = Answering();

        await Assert.ThrowsAsync<ConflictException>(() => SuggestAsync(agent, projectId));

        Assert.Null(agent.LastRequest);
    }

    [Fact]
    public async Task Suggest_ServiceNotConfigured_ThrowsServiceUnavailable()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var agent = new FakeAgentClient { IsConfigured = false };

        var error = await Assert.ThrowsAsync<ServiceUnavailableException>(() => SuggestAsync(agent, projectId));

        Assert.Equal("Yapay zekâ servisi bu ortamda açık değil.", error.Message);
        Assert.Null(agent.LastRequest);
    }

    [Fact]
    public async Task Suggest_ServiceFails_PassesTheErrorOn()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var agent = new FakeAgentClient { Failure = new ServiceUnavailableException("Yapay zekâ servisi cevap vermedi.") };

        var error = await Assert.ThrowsAsync<ServiceUnavailableException>(() => SuggestAsync(agent, projectId));

        Assert.Equal("Yapay zekâ servisi cevap vermedi.", error.Message);
    }

    // ---- What the AI service is sent ----

    [Fact]
    public async Task Suggest_SendsOnlyProjectCodeDateTrimmedNotesAndCurrentStep()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var project = await TestProjects.GetAsync(database, projectId);
        var agent = Answering();

        await SuggestAsync(agent, projectId, Notes("  Toplantı notları.  "));

        var sent = Assert.IsType<MeetingAgentRequest>(agent.LastRequest);
        Assert.Equal(project.Code, sent.ProjectCode);
        Assert.Equal(MeetingDate, sent.MeetingDate);
        Assert.Equal("Toplantı notları.", sent.Notes);
        // Faz 8: where the project stands, in place of the flow step.
        Assert.StartsWith("Durum: Devam Ediyor", sent.CurrentStep);
    }

    // ---- How the answer is split ----

    [Fact]
    public async Task Suggest_SplitsDecisionsActionsAndOthers()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var agent = Answering(
            Item("Decision", "  Raporlar PDF olarak da alınacak  ", ownerName: "Mert Kaya"),
            Item("Action", "Ekran taslakları", ownerName: "Müşteri BT", dueDate: MeetingDate.AddDays(7), "Termin belirsiz"),
            Item("Question", "Fotoğraflar kaç gün saklanacak?", ownerName: "  Saha Operasyon  "),
            Item("Dependency", "ERP test ortamı"));

        var result = await SuggestAsync(agent, projectId);

        Assert.Equal("ERP ve raporlar konuşuldu.", result.Summary);
        Assert.Equal("gemini-test", result.ModelName);

        // A decision is saved owned by whoever saves the minutes, so only its title and evidence are kept.
        var decision = Assert.Single(result.Decisions);
        Assert.Equal("Raporlar PDF olarak da alınacak", decision.Title);

        var action = Assert.Single(result.Actions);
        Assert.Equal("Ekran taslakları", action.Title);
        Assert.Equal(MeetingDate.AddDays(7), action.DueDate);
        Assert.Equal(["Termin belirsiz"], action.Warnings);
        Assert.Equal("Dayanak: Ekran taslakları", action.Evidence);

        Assert.Equal([OpenIssueType.Question, OpenIssueType.Dependency], result.Others.Select(x => x.Type));
        Assert.Equal("Saha Operasyon", result.Others[0].OwnerName);
        Assert.Null(result.Others[1].OwnerName);
    }

    [Fact]
    public async Task Suggest_UnknownTypeOrBlankTitle_IsSkippedAndCounted()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var agent = new FakeAgentClient
        {
            // The service already dropped 2 items it could not read.
            Result = new MeetingAgentResult("Özet", [
                Item("Action", "Geçerli aksiyon"),
                Item("Toplantı", "Bilinmeyen tür"),
                Item("Decision", "   "),
            ], InvalidCount: 2, "gemini-test"),
        };

        var result = await SuggestAsync(agent, projectId);

        Assert.Single(result.Actions);
        Assert.Empty(result.Decisions);
        Assert.Equal(4, result.SkippedCount);
    }

    // ---- Owner names (actions) ----

    [Theory]
    [InlineData("Can Öztürk")]
    [InlineData("can öztürk")]
    [InlineData("CAN ÖZTÜRK")]
    [InlineData("  Can Öztürk  ")]
    public async Task Suggest_OwnerIsAnActiveUser_SetsOwnerUserId(string ownerName)
    {
        var projectId = await TestProjects.CreateAsync(database);
        var developerId = await TestProjects.UserIdAsync(database, TestProjects.Developer);

        var result = await SuggestAsync(Answering(Item("Action", "Ekran taslakları", ownerName)), projectId);

        var action = Assert.Single(result.Actions);
        Assert.Equal(developerId, action.OwnerUserId);
        Assert.Null(action.OwnerName);
    }

    [Fact]
    public async Task Suggest_OwnerNameWithTurkishDottedCapitalI_FindsTheUser()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var analystId = await TestProjects.UserIdAsync(database, TestProjects.Analyst);

        // "ELİF" is the Turkish capital of "elif" (İ, not I).
        var result = await SuggestAsync(Answering(Item("Action", "Analiz dokümanı", "ELİF YILMAZ")), projectId);

        Assert.Equal(analystId, Assert.Single(result.Actions).OwnerUserId);
    }

    [Theory]
    [InlineData("Müşteri BT", "Müşteri BT")]
    [InlineData("  Depo Müdürü  ", "Depo Müdürü")]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    public async Task Suggest_OwnerIsNotAUser_KeepsTheName(string? ownerName, string? expected)
    {
        var projectId = await TestProjects.CreateAsync(database);

        var result = await SuggestAsync(Answering(Item("Action", "Aksiyon", ownerName)), projectId);

        var action = Assert.Single(result.Actions);
        Assert.Null(action.OwnerUserId);
        Assert.Equal(expected, action.OwnerName);
    }

    [Fact]
    public async Task Suggest_OwnerIsAnInactiveUser_IsNotMatched()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var name = $"Pasif Kişi {Guid.NewGuid():N}"[..20];
        await TestUsers.CreateAsync(database, password: null, isActive: false, fullName: name);

        var result = await SuggestAsync(Answering(Item("Action", "Aksiyon", name)), projectId);

        var action = Assert.Single(result.Actions);
        Assert.Null(action.OwnerUserId);
        Assert.Equal(name, action.OwnerName);
    }

    [Fact]
    public async Task Suggest_TwoActiveUsersWithTheSameName_LeavesTheChoiceToThePerson()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var name = $"Aynı Ad {Guid.NewGuid():N}"[..18];
        await TestUsers.CreateAsync(database, password: null, fullName: name);
        await TestUsers.CreateAsync(database, password: null, fullName: name);

        var result = await SuggestAsync(Answering(Item("Action", "Aksiyon", name)), projectId);

        var action = Assert.Single(result.Actions);
        Assert.Null(action.OwnerUserId);
        Assert.Equal(name, action.OwnerName);
    }

    [Fact]
    public async Task Suggest_FirstNameOfAParticipant_IsCompletedFromTheMinutesDraft()
    {
        // Faz 5 · F4: notes say "Can", the drafted participants say "Can Öztürk" (a user) and "Hakan Yıldız" (not one).
        var projectId = await TestProjects.CreateAsync(database);
        var developerId = await TestProjects.UserIdAsync(database, TestProjects.Developer);
        var agent = new FakeAgentClient
        {
            Result = new MeetingAgentResult(
                "Özet",
                [Item("Action", "Ekran taslakları", "Can"), Item("Action", "Depo listesi", "Hakan")],
                0,
                "gemini-test",
                new MeetingAgentMinutes(
                    "General", null,
                    [new MeetingAgentParticipant("Can Öztürk", null), new MeetingAgentParticipant("Hakan Yıldız", "Depo Sorumlusu")],
                    "- Ekranlar", null, null, [])),
        };

        var result = await SuggestAsync(agent, projectId);

        Assert.Equal(developerId, result.Actions[0].OwnerUserId);
        Assert.Null(result.Actions[1].OwnerUserId);
        Assert.Equal("Hakan Yıldız", result.Actions[1].OwnerName);
    }

    // ---- Faz 5 · F4 cross tests (PLANNING.md): Dide → Erva's modules ----

    [Fact]
    public async Task Suggest_FirstNameOfOneUserWithoutAMinutesDraft_IsThatUser()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var testerId = await TestProjects.UserIdAsync(database, "burak.sahin@isdlc.local");

        var result = await SuggestAsync(Answering(Item("Action", "Test senaryoları", "Burak")), projectId);

        var action = Assert.Single(result.Actions);
        Assert.Equal(testerId, action.OwnerUserId);
        Assert.Null(action.OwnerName);
    }

    [Fact]
    public async Task Suggest_FirstNameOfTwoParticipants_AddsTheWarningAfterTheAgentsOwnAndKeepsTheDueDate()
    {
        var projectId = await TestProjects.CreateAsync(database);
        var dueDate = new DateOnly(2026, 11, 12);
        var agent = new FakeAgentClient
        {
            Result = new MeetingAgentResult(
                "Özet",
                [Item("Action", "Depo listesi", "Hakan", dueDate, "Dayanak notlarda bulunamadı.")],
                0,
                "gemini-test",
                new MeetingAgentMinutes(
                    "General", null,
                    [new MeetingAgentParticipant("Hakan Yıldız", null), new MeetingAgentParticipant("Hakan Kara", null),
                        new MeetingAgentParticipant("  ", null)],
                    "- Depo", null, null, [])),
        };

        var action = Assert.Single((await SuggestAsync(agent, projectId)).Actions);

        Assert.Null(action.OwnerUserId);
        Assert.Equal("Hakan", action.OwnerName);
        Assert.Equal(dueDate, action.DueDate);
        Assert.Equal(
            ["Dayanak notlarda bulunamadı.", "“Hakan” birden fazla kişiye uyuyor: Hakan Kara, Hakan Yıldız. Sorumluyu seçin."],
            action.Warnings);
    }

    // ---- Minutes draft (type, participants with roles, agenda, summary, next steps) ----

    private static FakeAgentClient WithMinutes(MeetingAgentMinutes? minutes) =>
        new() { Result = new MeetingAgentResult("Özet", [], 0, "gemini-test", minutes) };

    private static readonly MeetingAgentParticipant[] TwoPeople =
        [new("Elif Yılmaz", "İş Analisti"), new("Can Öztürk", null)];

    private static MeetingAgentMinutes Minutes(
        string type = "General",
        IReadOnlyList<MeetingAgentParticipant>? participants = null,
        string agenda = "- Ekranlar",
        string? summary = " Ekran taslakları konuşuldu. ",
        string? nextSteps = "- Taslaklar müşteriye gönderilecek") =>
        new(type, " Ekranlar konuşulmuş. ", participants ?? TwoPeople, agenda, summary, nextSteps,
            ["Katılımcı notlarda geçmiyor: Müşteri BT"]);

    [Fact]
    public async Task Suggest_MinutesDraft_IsPassedOnWithTheMeetingTypeAndRoles()
    {
        var projectId = await TestProjects.CreateAsync(database);

        var result = await SuggestAsync(WithMinutes(Minutes(participants:
            [new("  Elif Yılmaz ", " İş Analisti "), new("Can Öztürk", "  "), new("   ", "Boş ad")])), projectId);

        var minutes = Assert.IsType<MinutesDraftDto>(result.Minutes);
        Assert.Equal(MeetingType.General, minutes.Type);
        Assert.Equal("Ekranlar konuşulmuş.", minutes.TypeReason);
        Assert.Equal([("Elif Yılmaz", "İş Analisti"), ("Can Öztürk", null)], minutes.Participants.Select(p => (p.Name, p.Role)));
        Assert.Equal("- Ekranlar", minutes.Agenda);
        Assert.Equal("Ekran taslakları konuşuldu.", minutes.Summary);
        Assert.Equal("- Taslaklar müşteriye gönderilecek", minutes.NextSteps);
        Assert.Equal(["Katılımcı notlarda geçmiyor: Müşteri BT"], minutes.Warnings);
    }

    [Fact]
    public async Task Suggest_NoMinutesDraft_ReturnsNull()
    {
        var projectId = await TestProjects.CreateAsync(database);

        var result = await SuggestAsync(WithMinutes(null), projectId);

        Assert.Null(result.Minutes);
    }

    [Theory]
    [InlineData("Party", "- Konu")]
    [InlineData("42", "- Konu")]
    [InlineData("Review", "")]
    [InlineData("Review", "   ")]
    public async Task Suggest_MinutesDraftWithUnknownTypeOrNoAgenda_IsDropped(string type, string agenda)
    {
        var projectId = await TestProjects.CreateAsync(database);

        var result = await SuggestAsync(WithMinutes(Minutes(type, agenda: agenda)), projectId);

        Assert.Null(result.Minutes);
    }

    [Fact]
    public async Task Suggest_MinutesDraftTheFormWouldReject_IsDropped()
    {
        var projectId = await TestProjects.CreateAsync(database);
        MeetingAgentParticipant[] Many(int count) => Enumerable.Range(1, count).Select(i => new MeetingAgentParticipant($"Kişi {i}", null)).ToArray();

        var nobody = await SuggestAsync(WithMinutes(Minutes(participants: [new("  ", "Rol")])), projectId);
        var tooManyPeople = await SuggestAsync(WithMinutes(Minutes(participants: Many(31))), projectId);
        var tooLongName = await SuggestAsync(WithMinutes(Minutes(participants: [new(new string('a', 101), null)])), projectId);
        var tooLongAgenda = await SuggestAsync(WithMinutes(Minutes(agenda: new string('a', 4001))), projectId);
        var thirty = await SuggestAsync(WithMinutes(Minutes(participants: Many(30))), projectId);

        Assert.Null(nobody.Minutes);
        Assert.Null(tooManyPeople.Minutes);
        Assert.Null(tooLongName.Minutes);
        Assert.Null(tooLongAgenda.Minutes);
        Assert.Equal(30, thirty.Minutes!.Participants.Count);
    }

    [Fact]
    public async Task Suggest_TooLongRoleSummaryOrNextSteps_AreDroppedOnTheirOwn()
    {
        var projectId = await TestProjects.CreateAsync(database);

        var result = await SuggestAsync(WithMinutes(Minutes(
            participants: [new("Elif Yılmaz", new string('r', 101))],
            summary: new string('s', 4001),
            nextSteps: new string('n', 2001))), projectId);

        var minutes = Assert.IsType<MinutesDraftDto>(result.Minutes);
        Assert.Null(Assert.Single(minutes.Participants).Role);
        Assert.Null(minutes.Summary);
        Assert.Null(minutes.NextSteps);
        Assert.Equal("- Ekranlar", minutes.Agenda);
    }
}
