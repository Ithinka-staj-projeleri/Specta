using System.Security.Claims;
using Isdlc.Api.Identity;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;
using Isdlc.Application.Identity.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Tenants;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Isdlc.Application.Tests.Identity;

/// <summary>
/// Someone who is no longer a company administrator keeps their token until it expires; it must not keep them an
/// administrator. A new password ends the sessions opened with the old one (docs/multi-tenancy.md → İstek başına). Runs the API's own gate, cache and current user on real records.
/// </summary>
[Collection("Database")]
public class StaleTokenTests(DatabaseFixture database)
{
    private const string OldPassword = "Eski-Parola-12345";
    private const string NewPassword = "Yeni-Parola-12345";

    private static readonly JwtOptions Jwt = new() { SigningKey = new string('k', 64) };

    [Fact]
    public async Task Request_AfterTheAdminMarkIsTakenAway_CannotGiveItBack()
    {
        var mert = await TestUsers.CreateAsync(database, null, isTenantAdmin: true);
        var elif = await TestUsers.CreateAsync(database, null, isTenantAdmin: true);
        using var cache = new MemoryCache(new MemoryCacheOptions());

        // Elif works as an administrator first, so the answer is in the cache.
        Assert.True(await RequestAsync(cache, elif, (_, user) => Task.FromResult(user.IsTenantAdmin)));

        await RequestAsync(cache, mert, (users, _) => users.UpdateAsync(elif.Id, Edit(elif, isTenantAdmin: false), default));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            RequestAsync(cache, elif, (users, _) => users.UpdateAsync(elif.Id, Edit(elif, isTenantAdmin: true), default)));
        Assert.False(await RequestAsync(cache, elif, (_, user) => Task.FromResult(user.IsTenantAdmin)));
    }

    [Fact]
    public async Task Request_AfterTheAdminMarkIsGiven_IsAdminWithoutSigningInAgain()
    {
        var mert = await TestUsers.CreateAsync(database, null, isTenantAdmin: true);
        var elif = await TestUsers.CreateAsync(database, null);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        Assert.False(await RequestAsync(cache, elif, (_, user) => Task.FromResult(user.IsTenantAdmin)));

        await RequestAsync(cache, mert, (users, _) => users.UpdateAsync(elif.Id, Edit(elif, isTenantAdmin: true), default));

        Assert.True(await RequestAsync(cache, elif, (_, user) => Task.FromResult(user.IsTenantAdmin)));
    }

    [Fact]
    public async Task Request_AfterThePasswordIsReset_IsSignedOutAtOnce()
    {
        var mert = await TestUsers.CreateAsync(database, OldPassword, isTenantAdmin: true);
        var elif = await TestUsers.CreateAsync(database, OldPassword);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var mertsToken = await SignInAsync(cache, mert, OldPassword);
        var stolen = await SignInAsync(cache, elif, OldPassword);
        Assert.Equal(200, await StatusAsync(cache, stolen)); // the answer is in the cache

        await RequestAsync(cache, mertsToken, async s =>
        {
            await s.Users.ResetPasswordAsync(elif.Id, new ResetPasswordDto { TemporaryPassword = NewPassword }, default);
            return 0;
        });

        Assert.Equal(401, await StatusAsync(cache, stolen));
        Assert.Equal(200, await StatusAsync(cache, mertsToken));
        // Elif's new sign-in is accepted; the temporary password must be changed first.
        Assert.Equal(403, await StatusAsync(cache, await SignInAsync(cache, elif, NewPassword)));
    }

    [Fact]
    public async Task Request_AfterTheUserChangesTheirPassword_OnlyThatSessionGoesOn()
    {
        var elif = await TestUsers.CreateAsync(database, OldPassword);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var here = await SignInAsync(cache, elif, OldPassword);
        var elsewhere = await SignInAsync(cache, elif, OldPassword);
        Assert.Equal(200, await StatusAsync(cache, elsewhere));

        var changed = await RequestAsync(cache, here, s => s.Auth.ChangePasswordAsync(
            elif.Id, new ChangePasswordDto { CurrentPassword = OldPassword, NewPassword = NewPassword }));

        Assert.Equal(401, await StatusAsync(cache, elsewhere));
        Assert.Equal(200, await StatusAsync(cache, changed.Token));
    }

    [Fact]
    public async Task Request_TokenFromBeforeTheStamp_WorksUntilThePasswordChanges()
    {
        var elif = await TestUsers.CreateAsync(database, OldPassword);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        var old = Principal(elif);

        Assert.Equal(200, await StatusAsync(cache, old));
        await RequestAsync(cache, await SignInAsync(cache, elif, OldPassword), s => s.Auth.ChangePasswordAsync(
            elif.Id, new ChangePasswordDto { CurrentPassword = OldPassword, NewPassword = NewPassword }));
        Assert.Equal(401, await StatusAsync(cache, old));
    }

    private sealed record Services(IUserAdminService Users, IAuthService Auth, ICurrentUserService CurrentUser);

    /// <summary>A token that says "administrator" and carries no security stamp: an old one.</summary>
    private static ClaimsPrincipal Principal(User user) => new(new ClaimsIdentity(
        [new Claim("sub", $"{user.Id}"), new Claim("tenant", $"{Tenant.IthinkaId}"), new Claim("tenantAdmin", "true")], "test"));

    /// <summary>What the API reads from a real token (its signature is not what is tested here).</summary>
    private static ClaimsPrincipal Principal(string token) =>
        new(new ClaimsIdentity(new JsonWebTokenHandler().ReadJsonWebToken(token).Claims, "test"));

    private async Task<string> SignInAsync(IMemoryCache cache, User user, string password)
    {
        await using var scope = database.CreateScope();
        var result = await Create(scope.ServiceProvider, cache, new DefaultHttpContext()).Auth
            .LoginAsync(new LoginDto { Email = user.Email, Password = password });
        return result!.Token;
    }

    private static Services Create(IServiceProvider provider, IMemoryCache cache, HttpContext context)
    {
        var db = provider.GetRequiredService<IApplicationDbContext>();
        var hasher = provider.GetRequiredService<IPasswordHasher>();
        var currentUser = new HttpCurrentUserService(new HttpContextAccessor { HttpContext = context });
        var forget = new AccountStatusCache(cache);
        return new Services(
            new UserAdminService(db, currentUser, hasher, forget, TimeProvider.System, new NoPasswordLinks()),
            new AuthService(db, hasher, new JwtTokenService(Jwt, TimeProvider.System), forget),
            currentUser);
    }

    private Task<T> RequestAsync<T>(IMemoryCache cache, User user, Func<IUserAdminService, ICurrentUserService, Task<T>> action) =>
        RequestAsync(cache, Principal(user), s => action(s.Users, s.CurrentUser));

    private Task<T> RequestAsync<T>(IMemoryCache cache, string token, Func<Services, Task<T>> action) =>
        RequestAsync(cache, Principal(token), action);

    /// <summary>One request through AccountGateMiddleware; it must be let through.</summary>
    private async Task<T> RequestAsync<T>(IMemoryCache cache, ClaimsPrincipal principal, Func<Services, Task<T>> action)
    {
        var result = default(T)!;
        var status = await SendAsync(cache, principal, async s => result = await action(s));
        Assert.Equal(200, status);
        return result;
    }

    private Task<int> StatusAsync(IMemoryCache cache, string token) => StatusAsync(cache, Principal(token));

    private Task<int> StatusAsync(IMemoryCache cache, ClaimsPrincipal principal) =>
        SendAsync(cache, principal, _ => Task.CompletedTask);

    private async Task<int> SendAsync(IMemoryCache cache, ClaimsPrincipal principal, Func<Services, Task> action)
    {
        await using var scope = database.CreateScope();
        await using var problems = new ServiceCollection().AddProblemDetails().AddLogging().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = problems, User = principal };
        var services = Create(scope.ServiceProvider, cache, context);

        var gate = new AccountGateMiddleware(_ => action(services), cache);
        await gate.InvokeAsync(context, new AccountStatusService(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>()));
        return context.Response.StatusCode;
    }

    private static UpdateUserDto Edit(User user, bool isTenantAdmin) =>
        new() { FullName = user.FullName, IsActive = true, IsTenantAdmin = isTenantAdmin };
}
