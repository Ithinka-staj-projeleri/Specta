using Isdlc.Application.Agents;
using Isdlc.Application.Chat;
using Isdlc.Application.Chat.Dtos;
using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Tests.Agents;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Domain.Agents;
using Isdlc.Domain.Chat;
using Isdlc.Domain.KnowledgeBase;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Chat;

/// <summary>
/// Mesajlar with the AI service replaced by FakeAgentClient and the hub by RecordingChatNotifier. Every test opens its
/// own users and projects, so conversations of other tests never mix in. Contract: docs/chat.md.
/// </summary>
[Collection("Database")]
public sealed class ChatServiceTests(DatabaseFixture database)
{
    private readonly RecordingChatNotifier _notifier = new();

    private async Task<T> AsAsync<T>(
        int userId, Func<IChatService, Task<T>> action, FakeAgentClient? agent = null, int tenantId = Tenant.IthinkaId)
    {
        await using var scope = tenantId == Tenant.IthinkaId ? database.CreateScope() : database.CreateScope(tenantId);
        var service = new ChatService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(userId, tenantId),
            agent ?? new FakeAgentClient(),
            _notifier,
            TimeProvider.System);
        return await action(service);
    }

    private async Task AsAsync(int userId, Func<IChatService, Task> action, FakeAgentClient? agent = null) =>
        await AsAsync(userId, async s => { await action(s); return true; }, agent);

    private async Task<int> NewUserAsync(bool isActive = true, int? tenantId = null) =>
        (await TestUsers.CreateAsync(database, password: null, isActive: isActive, tenantId: tenantId)).Id;

    /// <summary>A project with the given people assigned to it.</summary>
    private async Task<int> ProjectWithAsync(params int[] userIds)
    {
        var projectId = await TestProjects.CreateAsync(database);
        await TestProjects.SetAssigneesAsync(database, projectId, userIds);
        return projectId;
    }

    private static SendChatMessageDto Text(string text) => new() { Text = text };

    // ---- Direct ----

    [Fact]
    public async Task OpenDirect_Twice_ReturnsTheSameConversationEitherWay()
    {
        var a = await NewUserAsync();
        var b = await NewUserAsync();

        var first = await AsAsync(a, s => s.OpenDirectAsync(new() { UserId = b }, default));
        var second = await AsAsync(b, s => s.OpenDirectAsync(new() { UserId = a }, default));

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(ConversationKind.Direct, first.Kind);
        Assert.Equal([a, b], first.Members.Select(m => m.Id).Order());
        Assert.False(first.AssistantEnabled);
    }

    [Fact]
    public async Task OpenDirect_WithSelf_Rejected()
    {
        var a = await NewUserAsync();

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            AsAsync(a, s => s.OpenDirectAsync(new() { UserId = a }, default)));
        Assert.Equal(ChatRules.SelfMessage, error.Message);
    }

    [Fact]
    public async Task OpenDirect_InactiveOrOtherCompanyUser_Rejected()
    {
        var a = await NewUserAsync();
        var inactive = await NewUserAsync(isActive: false);
        var other = await NewUserAsync(tenantId: database.DenemeId);

        await Assert.ThrowsAsync<BusinessRuleException>(() => AsAsync(a, s => s.OpenDirectAsync(new() { UserId = inactive }, default)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => AsAsync(a, s => s.OpenDirectAsync(new() { UserId = other }, default)));
    }

    [Fact]
    public async Task Send_Direct_PushesToBothAndCountsUnreadForTheOther()
    {
        var a = await NewUserAsync();
        var b = await NewUserAsync();
        var conversation = await AsAsync(a, s => s.OpenDirectAsync(new() { UserId = b }, default));

        var message = await AsAsync(a, s => s.SendAsync(conversation.Id, Text("  Merhaba  "), default));

        Assert.Equal("Merhaba", message.Text);
        Assert.Equal(a, message.Sender!.Id);
        var pushed = Assert.Single(_notifier.Sent);
        Assert.Equal([a, b], pushed.UserIds.Order());
        Assert.Equal(0, (await AsAsync(a, s => s.GetUnreadCountAsync(default))).Count);
        Assert.Equal(1, (await AsAsync(b, s => s.GetUnreadCountAsync(default))).Count);

        await AsAsync(b, s => s.MarkReadAsync(conversation.Id, default));
        Assert.Equal(0, (await AsAsync(b, s => s.GetUnreadCountAsync(default))).Count);
    }

    [Fact]
    public async Task Get_SomebodyElsesDirectConversation_NotFound()
    {
        var a = await NewUserAsync();
        var b = await NewUserAsync();
        var outsider = await NewUserAsync();
        var conversation = await AsAsync(a, s => s.OpenDirectAsync(new() { UserId = b }, default));

        await Assert.ThrowsAsync<NotFoundException>(() => AsAsync(outsider, s => s.GetAsync(conversation.Id, default)));
        await Assert.ThrowsAsync<NotFoundException>(() =>
            AsAsync(outsider, s => s.SendAsync(conversation.Id, Text("Selam"), default)));
    }

    [Fact]
    public async Task Send_ToDeactivatedPerson_Conflict()
    {
        var a = await NewUserAsync();
        var b = await NewUserAsync();
        var conversation = await AsAsync(a, s => s.OpenDirectAsync(new() { UserId = b }, default));
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            await db.Users.Where(u => u.Id == b).ExecuteUpdateAsync(x => x.SetProperty(u => u.IsActive, false));
        }

        var view = await AsAsync(a, s => s.GetAsync(conversation.Id, default));
        Assert.False(view.CanWrite);
        Assert.Equal(ChatRules.InactivePersonMessage, view.CannotWriteReason);
        await Assert.ThrowsAsync<ConflictException>(() => AsAsync(a, s => s.SendAsync(conversation.Id, Text("Selam"), default)));
    }

    [Fact]
    public async Task AssistantReply_InDirectConversation_Rejected()
    {
        var a = await NewUserAsync();
        var b = await NewUserAsync();
        var agent = new FakeAgentClient();
        var conversation = await AsAsync(a, s => s.OpenDirectAsync(new() { UserId = b }, default));
        await AsAsync(a, s => s.SendAsync(conversation.Id, Text("@asistan merhaba"), default));

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            AsAsync(a, s => s.AssistantReplyAsync(conversation.Id, default), agent));
        Assert.Empty(agent.ChatRequests);
    }

    // ---- Project group ----

    [Fact]
    public async Task OpenProject_MembersAreComputedFromWhoWorksOnIt()
    {
        var assignee = await NewUserAsync();
        var workItemPerson = await NewUserAsync();
        var outsider = await NewUserAsync();
        var projectId = await ProjectWithAsync(assignee);
        await TestWorkItems.CreateAsync(database, projectId, assigneeIds: [workItemPerson]);

        var group = await AsAsync(assignee, s => s.OpenProjectAsync(new() { ProjectId = projectId }, default));
        var again = await AsAsync(workItemPerson, s => s.OpenProjectAsync(new() { ProjectId = projectId }, default));

        Assert.Equal(group.Id, again.Id);
        Assert.Equal(ConversationKind.Project, group.Kind);
        Assert.Contains(group.Members, m => m.Id == assignee);
        Assert.Contains(group.Members, m => m.Id == workItemPerson);
        Assert.DoesNotContain(group.Members, m => m.Id == outsider);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            AsAsync(outsider, s => s.OpenProjectAsync(new() { ProjectId = projectId }, default)));
        await Assert.ThrowsAsync<NotFoundException>(() => AsAsync(outsider, s => s.GetAsync(group.Id, default)));
    }

    [Fact]
    public async Task Send_ProjectGroup_ReachesPeopleAddedLaterToo()
    {
        var assignee = await NewUserAsync();
        var later = await NewUserAsync();
        var projectId = await ProjectWithAsync(assignee);
        var group = await AsAsync(assignee, s => s.OpenProjectAsync(new() { ProjectId = projectId }, default));

        // Getting a work item makes the person a member at once.
        await TestWorkItems.CreateAsync(database, projectId, assigneeIds: [later]);
        await AsAsync(assignee, s => s.SendAsync(group.Id, Text("Yarın demo var."), default));

        Assert.Contains(later, Assert.Single(_notifier.Sent).UserIds);
        Assert.Equal(1, (await AsAsync(later, s => s.GetUnreadCountAsync(default))).Count);
    }

    [Fact]
    public async Task List_ShowsEveryProjectOfThePersonOpenedOrNot()
    {
        var person = await NewUserAsync();
        var opened = await ProjectWithAsync(person);
        var notOpened = await ProjectWithAsync(person);
        await AsAsync(person, s => s.OpenProjectAsync(new() { ProjectId = opened }, default));

        var list = await AsAsync(person, s => s.ListAsync(default));

        Assert.NotNull(Assert.Single(list, i => i.ProjectId == opened && i.Kind == ConversationKind.Project).Id);
        Assert.Null(Assert.Single(list, i => i.ProjectId == notOpened && i.Kind == ConversationKind.Project).Id);
    }

    [Fact]
    public async Task Send_ProjectThatTakesNoRecords_Conflict()
    {
        var person = await NewUserAsync();
        var projectId = await ProjectWithAsync(person);
        var group = await AsAsync(person, s => s.OpenProjectAsync(new() { ProjectId = projectId }, default));
        await TestProjects.SetStatusAsync(database, projectId, ProjectStatus.Closed);

        var view = await AsAsync(person, s => s.GetAsync(group.Id, default));
        Assert.False(view.CanWrite);
        Assert.Equal(ProjectAccess.NotWritableMessage, view.CannotWriteReason);
        await Assert.ThrowsAsync<ConflictException>(() => AsAsync(person, s => s.SendAsync(group.Id, Text("Selam"), default)));
    }

    [Fact]
    public async Task AssistantReply_ProjectGroup_SendsHistoryAndProjectAndSavesTheAnswer()
    {
        var person = await NewUserAsync();
        var projectId = await ProjectWithAsync(person);
        await TestWorkItems.CreateAsync(database, projectId, title: "Kapsam onaylanır", assigneeIds: [person]);
        var agent = new FakeAgentClient { ChatReply = new("Kapsam görevi bekliyor.", [], [], "test-model") };
        var group = await AsAsync(person, s => s.OpenProjectAsync(new() { ProjectId = projectId }, default));
        await AsAsync(person, s => s.SendAsync(group.Id, Text("@asistan hangi görevler bekliyor?"), default));

        var reply = await AsAsync(person, s => s.AssistantReplyAsync(group.Id, default), agent);

        Assert.Equal(ChatAuthorKind.Assistant, reply.AuthorKind);
        Assert.Null(reply.Sender);
        Assert.Equal("Kapsam görevi bekliyor.", reply.Text);
        var sent = Assert.Single(agent.ChatRequests);
        Assert.Equal(Tenant.IthinkaId, sent.TenantId);
        Assert.Equal("@asistan hangi görevler bekliyor?", Assert.Single(sent.Messages).Text);
        Assert.Contains("Kapsam onaylanır", sent.ProjectContext);
        Assert.Equal(2, _notifier.Sent.Count);

        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        Assert.True(await db.AiUsages.AnyAsync(u => u.UserId == person && u.Assistant == AiAssistant.Chat && u.ProjectId == projectId));
    }

    // ---- Assistant ----

    [Fact]
    public async Task AssistantConversation_TitleFromFirstMessageAndOnlyItsOwnerSeesIt()
    {
        var person = await NewUserAsync();
        var outsider = await NewUserAsync();
        var conversation = await AsAsync(person, s => s.StartAssistantAsync(new(), default));
        Assert.Equal(ChatRules.NewAssistantTitle, conversation.Title);
        Assert.True(conversation.AssistantEnabled);

        await AsAsync(person, s => s.SendAsync(conversation.Id, Text("İzin nasıl alınır?\nAyrıntı"), default));

        Assert.Equal("İzin nasıl alınır?", (await AsAsync(person, s => s.GetAsync(conversation.Id, default))).Title);
        await Assert.ThrowsAsync<NotFoundException>(() => AsAsync(outsider, s => s.GetAsync(conversation.Id, default)));
    }

    [Fact]
    public async Task AssistantReply_NamesOnlyListedKnowledgeDocuments()
    {
        var person = await NewUserAsync();
        var listed = await AddDocumentAsync("İzin Yönetmeliği", removed: false);
        var removed = await AddDocumentAsync("Eski Yönetmelik", removed: true);
        var agent = new FakeAgentClient
        {
            ChatReply = new("İki hafta önce istenir.",
                [new KnowledgeAgentSource(listed, 0, "…", 0.8), new KnowledgeAgentSource(removed, 0, "…", 0.7)],
                [], "test-model"),
        };
        var conversation = await AsAsync(person, s => s.StartAssistantAsync(new(), default));
        await AsAsync(person, s => s.SendAsync(conversation.Id, Text("İzin ne zaman istenir?"), default));

        var reply = await AsAsync(person, s => s.AssistantReplyAsync(conversation.Id, default), agent);

        Assert.Equal("İki hafta önce istenir.\n\nKaynak: İzin Yönetmeliği", reply.Text);
        Assert.True(Assert.Single(agent.ChatRequests).UseKnowledge);
        Assert.Null(agent.ChatRequests[0].ProjectContext);
    }

    [Fact]
    public async Task AssistantReply_LastMessageIsTheAssistants_NothingToAnswer()
    {
        var person = await NewUserAsync();
        var agent = new FakeAgentClient();
        var conversation = await AsAsync(person, s => s.StartAssistantAsync(new(), default));

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            AsAsync(person, s => s.AssistantReplyAsync(conversation.Id, default), agent));
        Assert.Equal(ChatRules.NothingToAnswerMessage, error.Message);

        await AsAsync(person, s => s.SendAsync(conversation.Id, Text("Merhaba"), default));
        await AsAsync(person, s => s.AssistantReplyAsync(conversation.Id, default), agent);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            AsAsync(person, s => s.AssistantReplyAsync(conversation.Id, default), agent));
    }

    [Fact]
    public async Task AssistantReply_ServiceFails_PersonsMessageStays()
    {
        var person = await NewUserAsync();
        var agent = new FakeAgentClient { Failure = new ServiceUnavailableException("Servis meşgul.") };
        var conversation = await AsAsync(person, s => s.StartAssistantAsync(new(), default));
        await AsAsync(person, s => s.SendAsync(conversation.Id, Text("Merhaba"), default));

        await Assert.ThrowsAsync<ServiceUnavailableException>(() =>
            AsAsync(person, s => s.AssistantReplyAsync(conversation.Id, default), agent));

        var messages = await AsAsync(person, s => s.ListMessagesAsync(conversation.Id, null, default));
        Assert.Equal("Merhaba", Assert.Single(messages.Items).Text);
    }

    [Fact]
    public async Task AssistantReply_CompanyAiOff_ServiceNotCalled()
    {
        var person = await NewUserAsync(tenantId: database.DenemeId);
        var agent = new FakeAgentClient();
        var conversation = await AsAsync(person, s => s.StartAssistantAsync(new(), default), tenantId: database.DenemeId);
        Assert.False(conversation.AssistantEnabled);
        await AsAsync(person, s => s.SendAsync(conversation.Id, Text("Merhaba"), default), tenantId: database.DenemeId);

        await Assert.ThrowsAsync<ServiceUnavailableException>(() =>
            AsAsync(person, s => s.AssistantReplyAsync(conversation.Id, default), agent, database.DenemeId));
        Assert.Empty(agent.ChatRequests);
    }

    [Fact]
    public async Task Get_OtherCompanysConversation_NotFound()
    {
        var person = await NewUserAsync();
        var conversation = await AsAsync(person, s => s.StartAssistantAsync(new(), default));
        var other = await NewUserAsync(tenantId: database.DenemeId);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            AsAsync(other, s => s.GetAsync(conversation.Id, default), tenantId: database.DenemeId));
    }

    // ---- Messages ----

    [Fact]
    public async Task ListMessages_PagesOldestFirstWithBeforeId()
    {
        var person = await NewUserAsync();
        var conversation = await AsAsync(person, s => s.StartAssistantAsync(new(), default));
        for (var i = 1; i <= ChatRules.PageSize + 5; i++)
        {
            var n = i;
            await AsAsync(person, s => s.SendAsync(conversation.Id, Text($"Mesaj {n}"), default));
        }

        var latest = await AsAsync(person, s => s.ListMessagesAsync(conversation.Id, null, default));
        Assert.True(latest.HasMore);
        Assert.Equal(ChatRules.PageSize, latest.Items.Count);
        Assert.Equal("Mesaj 6", latest.Items[0].Text);
        Assert.Equal($"Mesaj {ChatRules.PageSize + 5}", latest.Items[^1].Text);

        var older = await AsAsync(person, s => s.ListMessagesAsync(conversation.Id, latest.Items[0].Id, default));
        Assert.False(older.HasMore);
        Assert.Equal(["Mesaj 1", "Mesaj 2", "Mesaj 3", "Mesaj 4", "Mesaj 5"], older.Items.Select(m => m.Text));
    }

    private async Task<int> AddDocumentAsync(string title, bool removed)
    {
        await using var scope = database.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var document = new KnowledgeDocument
        {
            Title = title,
            FileName = $"{title}.txt",
            ContentType = "text/plain",
            SizeBytes = 10,
            StorageKey = $"test/{Guid.NewGuid():N}",
            Status = KnowledgeDocumentStatus.Indexed,
            RemovedAt = removed ? DateTime.UtcNow : null,
        };
        db.KnowledgeDocuments.Add(document);
        await db.SaveChangesAsync();
        return document.Id;
    }
}

/// <summary>Keeps every pushed message instead of sending it over the hub.</summary>
public sealed class RecordingChatNotifier : IChatNotifier
{
    public List<(IReadOnlyCollection<int> UserIds, ChatMessageDto Message)> Sent { get; } = [];

    public Task MessageCreatedAsync(IReadOnlyCollection<int> userIds, ChatMessageDto message, CancellationToken cancellationToken)
    {
        Sent.Add((userIds, message));
        return Task.CompletedTask;
    }
}
