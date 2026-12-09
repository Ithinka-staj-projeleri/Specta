using Microsoft.AspNetCore.SignalR;

namespace Isdlc.Api.Chat;

/// <summary>
/// Mesajlar's live channel: /hubs/chat (docs/chat.md → 3). Only the server sends ("messageCreated"); writing always goes
/// through the API. Every connection joins its user's group, so a message reaches all of that person's tabs.
/// </summary>
public class ChatHub : Hub
{
    public const string Path = "/hubs/chat";

    public const string MessageCreated = "messageCreated";

    public static string UserGroup(int userId) => $"user-{userId}";

    public override async Task OnConnectedAsync()
    {
        // Sign-in is required (fallback policy); a token without a user is refused here.
        if (!int.TryParse(Context.User?.FindFirst("sub")?.Value, out var userId))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        await base.OnConnectedAsync();
    }
}
