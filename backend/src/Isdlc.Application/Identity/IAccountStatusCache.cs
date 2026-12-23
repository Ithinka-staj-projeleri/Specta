namespace Isdlc.Application.Identity;

/// <summary>
/// The API keeps whether a user may go on for a minute (docs/multi-tenancy.md → İstek başına). When an administrator
/// deactivates a user, or makes them an administrator or takes that away, or a password changes, the answer is forgotten
/// at once, so the change counts from the next request.
/// </summary>
public interface IAccountStatusCache
{
    void Forget(int userId, int? tenantId);
}
