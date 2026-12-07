using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Identity;

/// <summary>
/// A signed-in user's permissions (every one for a company administrator, PermissionRules), with the names of the company's administrators for the "whom to ask" part of a
/// refusal. Read from the database on each request, so a change by the administrator counts from the next one.
/// </summary>
public record UserAccess(int UserId, IReadOnlySet<Permission> Permissions, IReadOnlyList<string> TenantAdmins)
{
    public bool Has(Permission permission) => Permissions.Contains(permission);
}

/// <summary>
/// Permission queries every module shares. The company filter keeps them inside the request's company: another company's
/// user, permission or administrator is never found (docs/configurability.md → Giriş ve istek).
/// </summary>
public static class UserAccessQueries
{
    /// <summary>The active user's permissions and the company's administrators; null when the user is not an active one.</summary>
    public static async Task<UserAccess?> LoadAccessAsync(
        this IApplicationDbContext dbContext, int? userId, CancellationToken cancellationToken)
    {
        if (userId is not { } id)
        {
            return null;
        }

        var user = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == id && u.IsActive)
            .Select(u => new { u.IsTenantAdmin, Granted = u.Permissions.Select(p => p.Permission).ToList() })
            .SingleOrDefaultAsync(cancellationToken);
        if (user is null)
        {
            return null;
        }

        return new UserAccess(
            id,
            PermissionRules.Effective(user.IsTenantAdmin, user.Granted).ToHashSet(),
            await dbContext.TenantAdminNamesAsync(cancellationToken));
    }

    /// <summary>The company's active administrators, by name.</summary>
    public static async Task<IReadOnlyList<string>> TenantAdminNamesAsync(
        this IApplicationDbContext dbContext, CancellationToken cancellationToken) =>
        await dbContext.Users
            .AsNoTracking()
            .Where(u => u.IsTenantAdmin && u.IsActive)
            .OrderBy(u => u.FullName)
            .Select(u => u.FullName)
            .ToListAsync(cancellationToken);

    /// <summary>The user is active and has the permission, or is an administrator.</summary>
    public static Task<bool> IsActiveUserWithAsync(
        this IApplicationDbContext dbContext, int userId, Permission permission, CancellationToken cancellationToken) =>
        dbContext.Users.AnyAsync(
            u => u.Id == userId && u.IsActive && (u.IsTenantAdmin || u.Permissions.Any(p => p.Permission == permission)),
            cancellationToken);
}
