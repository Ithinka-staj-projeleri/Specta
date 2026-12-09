using Isdlc.Application.Agents;
using Isdlc.Application.Chat.Dtos;
using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Projects;
using Isdlc.Domain.Agents;
using Isdlc.Domain.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Isdlc.Application.Chat;

/// <summary>
/// Mesajlar: direct conversations between two people, a project team's group and conversations with the AI assistant.
/// Somebody else's conversation is not found (404). Every new message is pushed through <see cref="IChatNotifier"/>.
/// Contract: docs/chat.md.
/// </summary>
public class ChatService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    IAgentClient agents,
    IChatNotifier notifier,
    TimeProvider timeProvider,
    ILogger<ChatService>? logger = null) : IChatService
{
    private readonly AgentGate _gate = new(dbContext, currentUser, logger);

    public async Task<IReadOnlyList<ConversationListItemDto>> ListAsync(CancellationToken cancellationToken)
    {
        var userId = EnsureSignedIn();

        var projects = await dbContext.Projects
            .AsNoTracking()
            .Where(ProjectPeople.WorksOn(dbContext, userId))
            .Select(p => new { p.Id, p.Code, p.Name })
            .ToListAsync(cancellationToken);
        var projectIds = projects.Select(p => p.Id).ToList();

        var conversations = await dbContext.Conversations
            .AsNoTracking()
            .Where(c => (c.Kind == ConversationKind.Project && projectIds.Contains(c.ProjectId!.Value))
                || (c.Kind != ConversationKind.Project && c.Members.Any(m => m.UserId == userId)))
            .Select(c => new
            {
                c.Id,
                c.Kind,
                c.Title,
                c.ProjectId,
                ProjectCode = c.Project == null ? null : c.Project.Code,
                ProjectName = c.Project == null ? null : c.Project.Name,
                c.LastMessageAt,
                c.CreatedAt,
                Other = c.Kind == ConversationKind.Direct
                    ? c.Members.Where(m => m.UserId != userId)
                        .Select(m => new UserSummaryDto(m.UserId, m.User.FullName))
                        .FirstOrDefault()
                    : null,
            })
            .ToListAsync(cancellationToken);

        var ids = conversations.Select(c => c.Id).ToList();
        var unread = await UnreadByConversationAsync(ids, userId, cancellationToken);
        var lastMessages = await LastMessagesAsync(ids, cancellationToken);

        var items = conversations
            .Select(c => new ConversationListItemDto(
                c.Id,
                c.Kind,
                TitleOf(c.Kind, c.Title, c.ProjectCode, c.ProjectName, c.Other),
                c.ProjectId,
                c.ProjectCode,
                c.Other,
                lastMessages.GetValueOrDefault(c.Id),
                c.LastMessageAt,
                unread.GetValueOrDefault(c.Id)))
            .ToList();

        // Every project the person works on is listed, its group opened or not.
        var opened = conversations.Where(c => c.Kind == ConversationKind.Project).Select(c => c.ProjectId).ToHashSet();
        items.AddRange(projects
            .Where(p => !opened.Contains(p.Id))
            .Select(p => new ConversationListItemDto(
                null, ConversationKind.Project, ProjectTitle(p.Code, p.Name), p.Id, p.Code, null, null, null, 0)));

        return items
            .OrderByDescending(i => i.LastMessageAt ?? DateTime.MinValue)
            .ThenBy(i => i.Title, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("tr-TR"), true))
            .ToList();
    }

    public async Task<ChatUnreadCountDto> GetUnreadCountAsync(CancellationToken cancellationToken)
    {
        var userId = EnsureSignedIn();
        var ids = await VisibleConversations(userId).Select(c => c.Id).ToListAsync(cancellationToken);
        var unread = await UnreadByConversationAsync(ids, userId, cancellationToken);
        return new ChatUnreadCountDto(unread.Values.Sum());
    }

    public async Task<ConversationDto> OpenDirectAsync(OpenDirectConversationDto request, CancellationToken cancellationToken)
    {
        var userId = EnsureSignedIn();
        var otherId = request.UserId!.Value;
        if (otherId == userId)
        {
            throw new BusinessRuleException(ChatRules.SelfMessage);
        }

        // The company filter applies: another company's user is not found.
        if (!await dbContext.Users.AnyAsync(u => u.Id == otherId && u.IsActive, cancellationToken))
        {
            throw new BusinessRuleException(ProjectPeople.InactiveUserMessage);
        }

        var key = ChatRules.DirectKey(userId, otherId);
        var id = await dbContext.Conversations
            .Where(c => c.DirectKey == key)
            .Select(c => (long?)c.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (id is null)
        {
            id = await CreateAsync(
                new Conversation
                {
                    Kind = ConversationKind.Direct,
                    DirectKey = key,
                    Members = [new ConversationMember { UserId = userId }, new ConversationMember { UserId = otherId }],
                },
                () => dbContext.Conversations.Where(c => c.DirectKey == key),
                cancellationToken);
        }

        return await GetAsync(id.Value, cancellationToken);
    }

    public async Task<ConversationDto> OpenProjectAsync(OpenProjectConversationDto request, CancellationToken cancellationToken)
    {
        var userId = EnsureSignedIn();
        var projectId = request.ProjectId!.Value;
        await dbContext.GetProjectAsync(projectId, cancellationToken);

        if (!await IsProjectMemberAsync(projectId, userId, cancellationToken))
        {
            throw new ForbiddenException(ChatRules.NotProjectMemberMessage);
        }

        var id = await ProjectGroup(projectId).Select(c => (long?)c.Id).SingleOrDefaultAsync(cancellationToken)
            ?? await CreateAsync(
                new Conversation { Kind = ConversationKind.Project, ProjectId = projectId },
                () => ProjectGroup(projectId),
                cancellationToken);

        return await GetAsync(id, cancellationToken);
    }

    public async Task<ConversationDto> StartAssistantAsync(
        StartAssistantConversationDto request, CancellationToken cancellationToken)
    {
        var userId = EnsureSignedIn();

        // Everyone in the company sees every project, so any project may be the assistant's subject.
        if (request.ProjectId is { } projectId)
        {
            await dbContext.GetProjectAsync(projectId, cancellationToken);
        }

        var conversation = new Conversation
        {
            Kind = ConversationKind.Assistant,
            ProjectId = request.ProjectId,
            CreatedById = userId,
            CreatedAt = Now(),
            Members = [new ConversationMember { UserId = userId }],
        };
        dbContext.Conversations.Add(conversation);
        await dbContext.SaveChangesAsync(cancellationToken);

        return await GetAsync(conversation.Id, cancellationToken);
    }

    public async Task<ConversationDto> GetAsync(long id, CancellationToken cancellationToken)
    {
        var userId = EnsureSignedIn();
        var conversation = await LoadAsync(id, userId, cancellationToken);

        var memberIds = MemberIds(conversation);
        var members = await dbContext.Users
            .AsNoTracking()
            .Where(u => memberIds.Contains(u.Id))
            .OrderBy(u => u.FullName)
            .Select(u => new UserSummaryDto(u.Id, u.FullName))
            .ToListAsync(cancellationToken);

        var cannotWrite = await WhyCannotWriteAsync(conversation, userId, cancellationToken);
        var assistant = conversation.Kind != ConversationKind.Direct && cannotWrite is null
            && await IsAssistantAvailableAsync(cancellationToken);

        return new ConversationDto(
            conversation.Id,
            conversation.Kind,
            TitleOf(conversation.Kind, conversation.Title, conversation.ProjectCode, conversation.ProjectName,
                members.FirstOrDefault(m => m.Id != userId)),
            conversation.ProjectId,
            conversation.ProjectCode,
            conversation.ProjectName,
            members,
            cannotWrite is null,
            cannotWrite,
            assistant);
    }

    public async Task<ChatMessagePageDto> ListMessagesAsync(long id, long? beforeId, CancellationToken cancellationToken)
    {
        var userId = EnsureSignedIn();
        await LoadAsync(id, userId, cancellationToken);

        var page = await ToDto(dbContext.ChatMessages
                .AsNoTracking()
                .Where(m => m.ConversationId == id && (beforeId == null || m.Id < beforeId))
                .OrderByDescending(m => m.Id)
                .Take(ChatRules.PageSize + 1))
            .ToListAsync(cancellationToken);

        var hasMore = page.Count > ChatRules.PageSize;
        var items = page.Take(ChatRules.PageSize).Reverse().ToList();
        return new ChatMessagePageDto(items, hasMore);
    }

    public async Task<ChatMessageDto> SendAsync(long id, SendChatMessageDto request, CancellationToken cancellationToken)
    {
        var userId = EnsureSignedIn();
        var conversation = await LoadAsync(id, userId, cancellationToken);
        await EnsureWritableAsync(conversation, userId, cancellationToken);

        var text = request.Text!.Trim();
        if (text.Length == 0)
        {
            throw new FieldValidationException(new Dictionary<string, string[]> { ["text"] = ["Mesaj yazılmalıdır."] });
        }

        var message = await SaveMessageAsync(conversation, ChatAuthorKind.User, userId, text, cancellationToken);

        // Writing is reading: the person's own message does not count as unread, nor does anything before it.
        await MarkReadToAsync(id, userId, message.Id, cancellationToken);
        return message;
    }

    public async Task<ChatMessageDto> AssistantReplyAsync(long id, CancellationToken cancellationToken)
    {
        var userId = EnsureSignedIn();
        var tenantId = currentUser.TenantId!.Value;
        var conversation = await LoadAsync(id, userId, cancellationToken);
        if (conversation.Kind == ConversationKind.Direct)
        {
            throw new BusinessRuleException(ChatRules.AssistantNotInDirectMessage);
        }

        await EnsureWritableAsync(conversation, userId, cancellationToken);
        if (!agents.IsConfigured || !await agents.IsAvailableAsync(cancellationToken))
        {
            throw new ServiceUnavailableException(ChatRules.AssistantNotAvailableMessage);
        }

        var model = await _gate.EnsureCompanyAllowsAsync(sendsText: true, cancellationToken);

        var history = await dbContext.ChatMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == id)
            .OrderByDescending(m => m.Id)
            .Take(ChatRules.AssistantHistory)
            .Select(m => new ChatAgentMessage(
                m.Sender == null ? "Asistan" : m.Sender.FullName, m.AuthorKind == ChatAuthorKind.Assistant, m.Text))
            .ToListAsync(cancellationToken);
        history.Reverse();
        if (history.Count == 0 || history[^1].IsAssistant)
        {
            throw new BusinessRuleException(ChatRules.NothingToAnswerMessage);
        }

        var projectContext = await ChatContext.ForProjectAsync(dbContext, conversation.ProjectId, cancellationToken);
        var useKnowledge = await agents.IsKnowledgeAvailableAsync(cancellationToken);

        var reply = await _gate.TrackAsync(
            AiAssistant.Chat, conversation.ProjectId, model,
            () => agents.ReplyInChatAsync(
                new ChatAgentRequest(tenantId, history, projectContext, useKnowledge, model), cancellationToken),
            r => r.Usage,
            cancellationToken);

        // Only the company's documents that are still listed are named (as in the Bilgi Bankası's own answers).
        var documentIds = reply.Sources.Select(s => s.DocumentId).Distinct().ToList();
        var titles = documentIds.Count == 0
            ? []
            : await dbContext.KnowledgeDocuments
                .AsNoTracking()
                .Where(d => documentIds.Contains(d.Id) && d.RemovedAt == null)
                .Select(d => new { d.Id, d.Title })
                .ToListAsync(cancellationToken);
        var named = documentIds.Select(docId => titles.FirstOrDefault(t => t.Id == docId)?.Title)
            .OfType<string>()
            .ToList();

        var answer = string.IsNullOrWhiteSpace(reply.Answer) ? "Bu soruya bir cevap üretemedim." : reply.Answer;
        return await SaveMessageAsync(
            conversation, ChatAuthorKind.Assistant, null, ChatRules.WithSources(answer, named), cancellationToken);
    }

    public async Task MarkReadAsync(long id, CancellationToken cancellationToken)
    {
        var userId = EnsureSignedIn();
        await LoadAsync(id, userId, cancellationToken);

        var last = await dbContext.ChatMessages
            .Where(m => m.ConversationId == id)
            .MaxAsync(m => (long?)m.Id, cancellationToken);
        if (last is { } lastId)
        {
            await MarkReadToAsync(id, userId, lastId, cancellationToken);
        }
    }

    // ---- Access ----

    private sealed record ConversationRef(
        long Id, ConversationKind Kind, string? Title, int? ProjectId, string? ProjectCode, string? ProjectName);

    /// <summary>The conversation when the person sees it; 404 otherwise, so its existence is not told.</summary>
    private async Task<ConversationRef> LoadAsync(long id, int userId, CancellationToken cancellationToken)
    {
        var conversation = await dbContext.Conversations
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new ConversationRef(
                c.Id,
                c.Kind,
                c.Title,
                c.ProjectId,
                c.Project == null ? null : c.Project.Code,
                c.Project == null ? null : c.Project.Name))
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(ChatRules.NotFoundMessage);

        var sees = conversation.Kind == ConversationKind.Project
            ? await IsProjectMemberAsync(conversation.ProjectId!.Value, userId, cancellationToken)
            : await dbContext.ConversationMembers.AnyAsync(m => m.ConversationId == id && m.UserId == userId, cancellationToken);
        return sees ? conversation : throw new NotFoundException(ChatRules.NotFoundMessage);
    }

    /// <summary>Conversations the person sees: their own direct and assistant ones, and their projects' groups.</summary>
    private IQueryable<Conversation> VisibleConversations(int userId)
    {
        var projectIds = dbContext.Projects.Where(ProjectPeople.WorksOn(dbContext, userId)).Select(p => p.Id);
        return dbContext.Conversations.AsNoTracking()
            .Where(c => (c.Kind == ConversationKind.Project && projectIds.Contains(c.ProjectId!.Value))
                || (c.Kind != ConversationKind.Project && c.Members.Any(m => m.UserId == userId)));
    }

    private Task<bool> IsProjectMemberAsync(int projectId, int userId, CancellationToken cancellationToken) =>
        ProjectPeople.MemberIds(dbContext, projectId).AnyAsync(id => id == userId, cancellationToken);

    /// <summary>Who sees the conversation now: computed for a project group, the member rows otherwise.</summary>
    private IQueryable<int> MemberIds(ConversationRef conversation) =>
        conversation.Kind == ConversationKind.Project
            ? ProjectPeople.MemberIds(dbContext, conversation.ProjectId!.Value)
            : dbContext.ConversationMembers.Where(m => m.ConversationId == conversation.Id).Select(m => m.UserId);

    /// <summary>Null when the person may write; otherwise the Turkish reason (docs/chat.md → 1).</summary>
    private async Task<string?> WhyCannotWriteAsync(
        ConversationRef conversation, int userId, CancellationToken cancellationToken)
    {
        if (conversation.ProjectId is { } projectId)
        {
            var status = await dbContext.Projects
                .Where(p => p.Id == projectId)
                .Select(p => p.Status)
                .SingleAsync(cancellationToken);
            if (!ProjectStatusRules.TakesRecords(status))
            {
                return ProjectAccess.NotWritableMessage;
            }
        }

        if (conversation.Kind == ConversationKind.Direct)
        {
            var otherActive = await dbContext.ConversationMembers
                .Where(m => m.ConversationId == conversation.Id && m.UserId != userId)
                .AllAsync(m => m.User.IsActive, cancellationToken);
            if (!otherActive)
            {
                return ChatRules.InactivePersonMessage;
            }
        }

        return null;
    }

    private async Task EnsureWritableAsync(ConversationRef conversation, int userId, CancellationToken cancellationToken)
    {
        if (await WhyCannotWriteAsync(conversation, userId, cancellationToken) is { } reason)
        {
            throw new ConflictException(reason);
        }
    }

    private async Task<bool> IsAssistantAvailableAsync(CancellationToken cancellationToken) =>
        agents.IsConfigured
        && await agents.IsAvailableAsync(cancellationToken)
        && CompanyAiRules.MaySendText((await _gate.CompanyAiAsync(cancellationToken)).Switches);

    // ---- Writing ----

    /// <summary>
    /// Saves a new direct or project conversation. When the same one was opened at the same moment by the other person,
    /// the unique index refuses it and the one already saved is used.
    /// </summary>
    private async Task<long> CreateAsync(
        Conversation conversation, Func<IQueryable<Conversation>> existing, CancellationToken cancellationToken)
    {
        conversation.CreatedById = currentUser.UserId!.Value;
        conversation.CreatedAt = Now();
        dbContext.Conversations.Add(conversation);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return conversation.Id;
        }
        catch (DbUpdateException)
        {
            dbContext.Entry(conversation).State = EntityState.Detached;
            foreach (var member in conversation.Members)
            {
                dbContext.Entry(member).State = EntityState.Detached;
            }

            return await existing().Select(c => c.Id).SingleAsync(cancellationToken);
        }
    }

    private async Task<ChatMessageDto> SaveMessageAsync(
        ConversationRef conversation, ChatAuthorKind author, int? senderId, string text, CancellationToken cancellationToken)
    {
        var now = Now();
        var message = new ChatMessage
        {
            ConversationId = conversation.Id,
            AuthorKind = author,
            SenderId = senderId,
            Text = text,
            CreatedAt = now,
        };
        dbContext.ChatMessages.Add(message);

        var row = await dbContext.Conversations.SingleAsync(c => c.Id == conversation.Id, cancellationToken);
        row.LastMessageAt = now;
        if (row.Kind == ConversationKind.Assistant && row.Title is null && author == ChatAuthorKind.User)
        {
            row.Title = ChatRules.TitleFrom(text);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var dto = await ToDto(dbContext.ChatMessages.AsNoTracking().Where(m => m.Id == message.Id))
            .SingleAsync(cancellationToken);
        var recipients = await MemberIds(conversation).ToListAsync(cancellationToken);
        await notifier.MessageCreatedAsync(recipients, dto, cancellationToken);
        return dto;
    }

    private async Task MarkReadToAsync(long conversationId, int userId, long messageId, CancellationToken cancellationToken)
    {
        var member = await dbContext.ConversationMembers
            .SingleOrDefaultAsync(m => m.ConversationId == conversationId && m.UserId == userId, cancellationToken);
        if (member is null)
        {
            // A project group keeps no member rows until someone reads it.
            member = new ConversationMember { ConversationId = conversationId, UserId = userId, LastReadMessageId = messageId };
            dbContext.ConversationMembers.Add(member);
        }
        else if ((member.LastReadMessageId ?? 0) < messageId)
        {
            member.LastReadMessageId = messageId;
        }
        else
        {
            return;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The same person read the group in another tab at the same moment; their row is there now.
            dbContext.Entry(member).State = EntityState.Detached;
        }
    }

    // ---- Reading ----

    private async Task<Dictionary<long, int>> UnreadByConversationAsync(
        List<long> ids, int userId, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        return await dbContext.ChatMessages
            .AsNoTracking()
            .Where(m => ids.Contains(m.ConversationId)
                && (m.SenderId == null || m.SenderId != userId)
                && m.Id > (dbContext.ConversationMembers
                    .Where(x => x.ConversationId == m.ConversationId && x.UserId == userId)
                    .Select(x => x.LastReadMessageId)
                    .FirstOrDefault() ?? 0))
            .GroupBy(m => m.ConversationId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);
    }

    private async Task<Dictionary<long, ChatMessageDto>> LastMessagesAsync(
        List<long> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var lastIds = dbContext.ChatMessages
            .Where(m => ids.Contains(m.ConversationId))
            .GroupBy(m => m.ConversationId)
            .Select(g => g.Max(m => m.Id));

        return await ToDto(dbContext.ChatMessages.AsNoTracking().Where(m => lastIds.Contains(m.Id)))
            .ToDictionaryAsync(m => m.ConversationId, cancellationToken);
    }

    private IQueryable<ChatMessageDto> ToDto(IQueryable<ChatMessage> query) =>
        query.Select(m => new ChatMessageDto(
            m.Id,
            m.ConversationId,
            m.AuthorKind,
            m.Sender == null ? null : new UserSummaryDto(m.Sender.Id, m.Sender.FullName),
            m.Text,
            m.CreatedAt));

    private IQueryable<Conversation> ProjectGroup(int projectId) =>
        dbContext.Conversations.Where(c => c.Kind == ConversationKind.Project && c.ProjectId == projectId);

    private static string TitleOf(
        ConversationKind kind, string? title, string? projectCode, string? projectName, UserSummaryDto? other) =>
        kind switch
        {
            ConversationKind.Direct => other?.FullName ?? "Özel konuşma",
            ConversationKind.Project => ProjectTitle(projectCode, projectName),
            _ => title ?? ChatRules.NewAssistantTitle,
        };

    private static string ProjectTitle(string? code, string? name) => $"{code} · {name}";

    private int EnsureSignedIn() =>
        currentUser.UserId is { } userId && currentUser.TenantId is not null
            ? userId
            : throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");

    private DateTime Now() => timeProvider.GetUtcNow().UtcDateTime;
}
