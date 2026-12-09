using Isdlc.Application.Chat;
using Isdlc.Application.Chat.Dtos;
using Microsoft.AspNetCore.SignalR;

namespace Isdlc.Api.Chat;

/// <summary>Pushes new messages over <see cref="ChatHub"/>. The message is already saved: a failure is only logged.</summary>
public class SignalRChatNotifier(IHubContext<ChatHub> hub, ILogger<SignalRChatNotifier> logger) : IChatNotifier
{
    public async Task MessageCreatedAsync(
        IReadOnlyCollection<int> userIds, ChatMessageDto message, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return;
        }

        try
        {
            await hub.Clients
                .Groups(userIds.Select(ChatHub.UserGroup).ToList())
                .SendAsync(ChatHub.MessageCreated, message, CancellationToken.None);
        }
        catch (Exception error)
        {
            logger.LogError(error, "Chat message {MessageId} could not be pushed", message.Id);
        }
    }
}
