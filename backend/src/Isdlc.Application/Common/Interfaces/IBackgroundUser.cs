namespace Isdlc.Application.Common.Interfaces;

/// <summary>
/// Lets background work (the Azure DevOps synchronization) run as a user of one company for the rest of its DI scope, so
/// the audit fields have someone to name. Requests never call it. Contract: docs/azure-devops.md → 5.3.
/// </summary>
public interface IBackgroundUser
{
    /// <summary>From now on ICurrentUserService is this user of this company (never an administrator).</summary>
    void ActAs(int userId, int tenantId);
}
