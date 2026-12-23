namespace Isdlc.Application.Identity;

/// <summary>
/// Whether a signed-in user may go on: the user is active, still of the company in their token, and the company is
/// active. Checked on every request (the API caches the answer for a minute), so a deactivated user or company is
/// signed out without waiting for the token to expire (docs/multi-tenancy.md → İstek başına). It also tells whether the
/// user is a company administrator now: the token does not say it, so taking it away counts at once. The security stamp
/// tells whether the token is older than the user's last password.
/// </summary>
public interface IAccountStatusService
{
    Task<AccountStatus> GetAsync(int userId, int? tenantId, CancellationToken cancellationToken);
}

/// <summary>IsTenantAdmin is false and SecurityStamp is empty whenever IsActive is false.</summary>
public record AccountStatus(bool IsActive, bool IsTenantAdmin, string SecurityStamp);
