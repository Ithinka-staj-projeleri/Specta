using Isdlc.Api.Common;
using Isdlc.Application.Chat;
using Isdlc.Application.Chat.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Isdlc.Api.Controllers;

/// <summary>
/// Mesajlar: /api/v1/chat. Direct conversations, project groups and the AI assistant; new messages are also pushed over
/// the hub /hubs/chat. Somebody else's conversation is 404. Contract: docs/chat.md.
/// </summary>
public class ChatController(IChatService chatService) : ApiControllerBase
{
    /// <summary>The person's conversations, the latest first; every project they work on is listed.</summary>
    [HttpGet("conversations")]
    public Task<IReadOnlyList<ConversationListItemDto>> List(CancellationToken cancellationToken) =>
        chatService.ListAsync(cancellationToken);

    /// <summary>The number in the menu.</summary>
    [HttpGet("unread-count")]
    public Task<ChatUnreadCountDto> UnreadCount(CancellationToken cancellationToken) =>
        chatService.GetUnreadCountAsync(cancellationToken);

    /// <summary>Opens the direct conversation with the person, or returns the one there is.</summary>
    [HttpPost("conversations/direct")]
    [ProducesResponseType<ConversationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<ConversationDto> OpenDirect(OpenDirectConversationDto request, CancellationToken cancellationToken) =>
        chatService.OpenDirectAsync(request, cancellationToken);

    /// <summary>Opens the project's group, or returns the one there is. Only for people who work on the project.</summary>
    [HttpPost("conversations/project")]
    [ProducesResponseType<ConversationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ConversationDto> OpenProject(OpenProjectConversationDto request, CancellationToken cancellationToken) =>
        chatService.OpenProjectAsync(request, cancellationToken);

    /// <summary>A new conversation with the assistant, about a project when one is given.</summary>
    [HttpPost("conversations/assistant")]
    [ProducesResponseType<ConversationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ConversationDto> StartAssistant(
        StartAssistantConversationDto request, CancellationToken cancellationToken) =>
        chatService.StartAssistantAsync(request, cancellationToken);

    [HttpGet("conversations/{id:long}")]
    [ProducesResponseType<ConversationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ConversationDto> Get(long id, CancellationToken cancellationToken) =>
        chatService.GetAsync(id, cancellationToken);

    /// <summary>At most 50 messages, oldest first; ?beforeId= for older ones.</summary>
    [HttpGet("conversations/{id:long}/messages")]
    [ProducesResponseType<ChatMessagePageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ChatMessagePageDto> Messages(long id, [FromQuery] long? beforeId, CancellationToken cancellationToken) =>
        chatService.ListMessagesAsync(id, beforeId, cancellationToken);

    [HttpPost("conversations/{id:long}/messages")]
    [ProducesResponseType<ChatMessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ChatMessageDto> Send(long id, SendChatMessageDto request, CancellationToken cancellationToken) =>
        chatService.SendAsync(id, request, cancellationToken);

    /// <summary>The assistant answers the latest messages; the answer is saved and pushed like any message.</summary>
    [HttpPost("conversations/{id:long}/assistant-reply")]
    [ProducesResponseType<ChatMessageDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public Task<ChatMessageDto> AssistantReply(long id, CancellationToken cancellationToken) =>
        chatService.AssistantReplyAsync(id, cancellationToken);

    /// <summary>Marks the conversation read up to its last message.</summary>
    [HttpPost("conversations/{id:long}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkRead(long id, CancellationToken cancellationToken)
    {
        await chatService.MarkReadAsync(id, cancellationToken);
        return NoContent();
    }
}
