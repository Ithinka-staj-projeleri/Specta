using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;

namespace Isdlc.Api.Identity;

/// <summary>
/// Reads the signed-in user from the JWT: the Id from "sub", the company from "tenant". Null when nobody is signed in.
/// A token from before Phase 6 has no "tenant": its user sees no company record until signing in again.
/// </summary>
public class HttpCurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    public int? UserId => ReadInt("sub");

    public int? TenantId => ReadInt(JwtTokenService.TenantClaim);

    /// <summary>
    /// Read from the database by AccountGateMiddleware, not from the token: someone who is no longer an administrator would
    /// otherwise stay one until the token expires, and could make themselves one again.
    /// </summary>
    public bool IsTenantAdmin =>
        httpContextAccessor.HttpContext?.Items[AccountGateMiddleware.StatusKey] is AccountStatus { IsTenantAdmin: true };

    public bool IsPlatformAdmin => Read(JwtTokenService.PlatformAdminClaim) == "true";

    private string? Read(string claim) => httpContextAccessor.HttpContext?.User.FindFirst(claim)?.Value;

    private int? ReadInt(string claim) => int.TryParse(Read(claim), out var value) ? value : null;
}
