using Isdlc.Domain.Identity;

namespace Isdlc.Application.Notifications;

/// <summary>
/// In-app notifications. Other modules send notifications only through this interface.
/// NotificationService writes them for the users (docs/notifications-api.md); a failure there never fails the caller.
/// </summary>
public interface INotificationService
{
    /// <summary>Notifies every active user with the permission (e.g. a work item marked "Onay gerekir" waits for "Onay").</summary>
    Task NotifyPermissionAsync(Permission permission, int projectId, string message, CancellationToken cancellationToken);

    Task NotifyUsersAsync(IEnumerable<int> userIds, int projectId, string message, CancellationToken cancellationToken);

    /// <summary>
    /// A message of the assistant, written in the background as the user it works for (the request triage): that user gets
    /// it too, since it is not their own action.
    /// </summary>
    Task NotifyFromAssistantAsync(IEnumerable<int> userIds, int projectId, string message, CancellationToken cancellationToken);
}
