using Isdlc.Application.Common.Interfaces;

namespace Isdlc.Api.Identity;

/// <summary>
/// ICurrentUserService of a DI scope: the signed-in user of the request (HttpCurrentUserService), unless background work
/// said whom it runs as (IBackgroundUser.ActAs, docs/azure-devops.md → 5.3).
/// </summary>
public sealed class CurrentUserService(HttpCurrentUserService http) : ICurrentUserService, IBackgroundUser
{
    private (int UserId, int TenantId)? _actingAs;

    public int? UserId => _actingAs is { } acting ? acting.UserId : http.UserId;

    public int? TenantId => _actingAs is { } acting ? acting.TenantId : http.TenantId;

    public bool IsTenantAdmin => _actingAs is null && http.IsTenantAdmin;

    public bool IsPlatformAdmin => _actingAs is null && http.IsPlatformAdmin;

    public void ActAs(int userId, int tenantId) => _actingAs = (userId, tenantId);
}
