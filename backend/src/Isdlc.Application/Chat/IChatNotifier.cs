using Isdlc.Application.Chat.Dtos;

namespace Isdlc.Application.Chat;

/// <summary>
/// Pushes a new message to the people who see the conversation (SignalR in the API, docs/chat.md → 3). Called after the
/// message is saved; a failure is logged by the implementation and never undoes the message.
/// </summary>
public interface IChatNotifier
{
    Task MessageCreatedAsync(IReadOnlyCollection<int> userIds, ChatMessageDto message, CancellationToken cancellationToken);
}
