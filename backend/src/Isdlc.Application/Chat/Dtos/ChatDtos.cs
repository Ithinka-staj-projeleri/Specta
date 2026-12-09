using System.ComponentModel.DataAnnotations;
using Isdlc.Application.Common.Models;
using Isdlc.Domain.Chat;

namespace Isdlc.Application.Chat.Dtos;

/// <summary>
/// A row of GET /api/v1/chat/conversations. Id is null for a project the person works on whose group has not been opened
/// yet (POST /chat/conversations/project opens it). OtherUser only for a direct conversation.
/// </summary>
public record ConversationListItemDto(
    long? Id,
    ConversationKind Kind,
    string Title,
    int? ProjectId,
    string? ProjectCode,
    UserSummaryDto? OtherUser,
    ChatMessageDto? LastMessage,
    DateTime? LastMessageAt,
    int UnreadCount);

/// <summary>
/// GET /api/v1/chat/conversations/{id}. Members: the people who see it now (computed for a project group).
/// CanWrite false with the reason when a message cannot be sent; AssistantEnabled when the assistant may answer here.
/// </summary>
public record ConversationDto(
    long Id,
    ConversationKind Kind,
    string Title,
    int? ProjectId,
    string? ProjectCode,
    string? ProjectName,
    IReadOnlyList<UserSummaryDto> Members,
    bool CanWrite,
    string? CannotWriteReason,
    bool AssistantEnabled);

/// <summary>A message; Sender is null for the assistant.</summary>
public record ChatMessageDto(
    long Id,
    long ConversationId,
    ChatAuthorKind AuthorKind,
    UserSummaryDto? Sender,
    string Text,
    DateTime CreatedAt);

/// <summary>Oldest first; HasMore when older messages are left (ask again with beforeId = the first Id).</summary>
public record ChatMessagePageDto(IReadOnlyList<ChatMessageDto> Items, bool HasMore);

public record ChatUnreadCountDto(int Count);

public class OpenDirectConversationDto
{
    [Required(ErrorMessage = "Kişi seçilmelidir.")]
    public int? UserId { get; set; }
}

public class OpenProjectConversationDto
{
    [Required(ErrorMessage = "Proje seçilmelidir.")]
    public int? ProjectId { get; set; }
}

public class StartAssistantConversationDto
{
    /// <summary>Optional: the project the assistant should know.</summary>
    public int? ProjectId { get; set; }
}

public class SendChatMessageDto
{
    [Required(ErrorMessage = "Mesaj yazılmalıdır.")]
    [MaxLength(ChatMessage.MaxTextLength, ErrorMessage = "Mesaj en fazla 4000 karakter olabilir.")]
    public string? Text { get; set; }
}
