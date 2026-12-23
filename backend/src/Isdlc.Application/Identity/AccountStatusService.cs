using Isdlc.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Identity;

public class AccountStatusService(IApplicationDbContext db) : IAccountStatusService
{
    private static readonly AccountStatus Refused = new(IsActive: false, IsTenantAdmin: false, SecurityStamp: string.Empty);

    public async Task<AccountStatus> GetAsync(int userId, int? tenantId, CancellationToken cancellationToken)
    {
        // tenant: the signed-in user's own row, found by the id in their token. The Platform Administrator has no
        // company, so the filter would never find them (docs/multi-tenancy.md → Okuma kuralı).
        var user = await db.Users.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.IsActive, u.TenantId, u.IsTenantAdmin, u.SecurityStamp })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is not { IsActive: true } || user.TenantId != tenantId)
        {
            return Refused;
        }

        var companyIsActive = user.TenantId is not { } id
            || await db.Tenants.AnyAsync(t => t.Id == id && t.IsActive, cancellationToken);
        return companyIsActive ? new AccountStatus(true, user.IsTenantAdmin, user.SecurityStamp) : Refused;
    }
}
