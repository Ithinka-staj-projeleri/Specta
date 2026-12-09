using Isdlc.Application.Chat.Dtos;

namespace Isdlc.Application.Chat;

/// <summary>Mesajlar: direct conversations, project groups and the assistant. Contract: docs/chat.md.</summary>
public interface IChatService
{
    Task<IReadOnlyList<ConversationListItemDto>> ListAsync(CancellationToken cancellationToken);

    Task<ChatUnreadCountDto> GetUnreadCountAsync(CancellationToken cancellationToken);

    Task<ConversationDto> OpenDirectAsync(OpenDirectConversationDto request, CancellationToken cancellationToken);

    Task<ConversationDto> OpenProjectAsync(OpenProjectConversationDto request, CancellationToken cancellationToken);

    Task<ConversationDto> StartAssistantAsync(StartAssistantConversationDto request, CancellationToken cancellationToken);

    Task<ConversationDto> GetAsync(long id, CancellationToken cancellationToken);

    Task<ChatMessagePageDto> ListMessagesAsync(long id, long? beforeId, CancellationToken cancellationToken);

    Task<ChatMessageDto> SendAsync(long id, SendChatMessageDto request, CancellationToken cancellationToken);

    Task<ChatMessageDto> AssistantReplyAsync(long id, CancellationToken cancellationToken);

    Task MarkReadAsync(long id, CancellationToken cancellationToken);
}
