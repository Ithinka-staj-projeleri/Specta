using Isdlc.Application.Agents;
using Isdlc.Application.Agents.Dtos;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Agents;

/// <summary>
/// "E-postadan doldur" in the new request form, with the AI service replaced by FakeAgentClient (no model is called).
/// Expectations: docs/projects-api.md → "Yapay zekâ: e-postadan talep taslağı".
/// </summary>
[Collection("Database")]
public class RequestDraftTests(DatabaseFixture database)
{
    private const string Email = "  Kimden: Ayşe Kaya\nDepo stok takip ekranı istiyoruz.  ";

    private async Task<RequestDraftDto> DraftAsync(FakeAgentClient agent, string? email = TestProjects.Analyst)
    {
        var userId = email is null ? (int?)null : await TestProjects.UserIdAsync(database, email);
        await using var scope = database.CreateScope();
        var service = new AgentService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(userId), agent);
        return await service.DraftRequestFromEmailAsync(new DraftRequestFromEmailDto { EmailText = Email }, CancellationToken.None);
    }

    private static RequestAgentDraft Draft(
        string? name = "Depo stok takip ekranı", string? description = "Stok durumu anlık izlenecek.\n\nTalep eden: Ayşe Kaya",
        DateOnly? dueDate = null, string? type = "Bug", string? priority = "Urgent") =>
        new(name, description, dueDate, ["İmzadan tahmin edildi."], "gemini-test", Type: type, Priority: priority);

    [Fact]
    public async Task Draft_Analyst_GetsTheFormAndOnlyTheTrimmedEmailIsSent()
    {
        var agent = new FakeAgentClient { RequestDraft = Draft(dueDate: new DateOnly(2026, 12, 31)) };

        var draft = await DraftAsync(agent);

        Assert.Equal("Depo stok takip ekranı", draft.Name);
        Assert.Equal("Stok durumu anlık izlenecek.\n\nTalep eden: Ayşe Kaya", draft.Description);
        Assert.Equal(RequestType.Bug, draft.Type);
        Assert.Equal(ProjectPriority.Urgent, draft.Priority);
        Assert.Equal(new DateOnly(2026, 12, 31), draft.DueDate);
        Assert.Equal(["İmzadan tahmin edildi."], draft.Warnings);
        Assert.Equal("gemini-test", draft.ModelName);
        Assert.Equal(Email.Trim(), agent.LastRequestDraftRequest!.EmailText);
    }

    [Theory]
    [InlineData(TestProjects.Developer)]
    [InlineData(TestProjects.ProjectManager)]
    [InlineData(null)]
    public async Task Draft_NotAnAnalyst_IsForbiddenAndTheServiceIsNotCalled(string? email)
    {
        var agent = new FakeAgentClient();

        await Assert.ThrowsAsync<ForbiddenException>(() => DraftAsync(agent, email));

        Assert.False(agent.WasCalled);
    }

    [Fact]
    public async Task Draft_ServiceNotConfigured_Is503()
    {
        await Assert.ThrowsAsync<ServiceUnavailableException>(() => DraftAsync(new FakeAgentClient { IsConfigured = false }));
    }

    [Fact]
    public async Task Draft_InactiveAnalyst_IsForbiddenAndTheServiceIsNotCalled()
    {
        var user = await TestUsers.CreateAsync(database, password: null, isActive: false, permission: Permission.Analysis);
        var agent = new FakeAgentClient();
        await using var scope = database.CreateScope();
        var service = new AgentService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(user.Id), agent);

        var error = await Assert.ThrowsAsync<ForbiddenException>(() =>
            service.DraftRequestFromEmailAsync(new DraftRequestFromEmailDto { EmailText = Email }, CancellationToken.None));

        Assert.StartsWith("Talep açmak için «Talep Açma» yetkisi gerekir. Şirket yöneticinizden isteyin: ", error.Message);
        Assert.Contains("Mert Kaya", error.Message);
        Assert.False(agent.WasCalled);
    }

    [Fact]
    public async Task Draft_TodayIsSentForRelativeDates()
    {
        var agent = new FakeAgentClient();
        var before = DateOnly.FromDateTime(DateTime.UtcNow);

        await DraftAsync(agent);

        var today = agent.LastRequestDraftRequest!.Today;
        Assert.InRange(today, before, DateOnly.FromDateTime(DateTime.UtcNow));
    }

    [Fact]
    public async Task Draft_Texts_AreTrimmedAndBlankOnesAreNull()
    {
        var draft = await DraftAsync(new FakeAgentClient { RequestDraft = Draft(name: "  Depo stok takip ekranı  ", description: "   ") });

        Assert.Equal("Depo stok takip ekranı", draft.Name);
        Assert.Null(draft.Description);
    }

    [Fact]
    public async Task Draft_TextsAtTheFormsLimit_AreKept()
    {
        var draft = await DraftAsync(new FakeAgentClient
        {
            RequestDraft = Draft(name: new string('a', 200), description: new string('b', 4000)),
        });

        Assert.Equal(200, draft.Name!.Length);
        Assert.Equal(4000, draft.Description!.Length);
    }

    [Fact]
    public async Task Draft_TextsOverTheFormsLimit_AreEachDropped()
    {
        var draft = await DraftAsync(new FakeAgentClient
        {
            RequestDraft = Draft(name: new string('a', 201), description: new string('b', 4001), dueDate: new DateOnly(2027, 1, 1)),
        });

        Assert.Null(draft.Name);
        Assert.Null(draft.Description);
        Assert.Equal(new DateOnly(2027, 1, 1), draft.DueDate);
    }

    [Theory]
    [InlineData("Story", "Critical")]
    [InlineData("bug", "urgent")] // only the exact names
    [InlineData("1", "3")] // never a number
    [InlineData(null, null)]
    public async Task Draft_UnknownTypeOrPriority_IsLeftEmpty(string? type, string? priority)
    {
        var draft = await DraftAsync(new FakeAgentClient { RequestDraft = Draft(type: type, priority: priority) });

        Assert.Null(draft.Type);
        Assert.Null(draft.Priority);
    }
}
