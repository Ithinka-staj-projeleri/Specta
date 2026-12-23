using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;
using Isdlc.Application.Identity.Dtos;
using Isdlc.Application.Tenants;
using Isdlc.Application.Tenants.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.Identity;

/// <summary>Invitations and "Parolamı unuttum" on a real database, with the mails kept in a list (docs/email-invitations.md).</summary>
[Collection("Database")]
public class PasswordLinkServiceTests(DatabaseFixture database)
{
    private const string Password = "Yeni-Parola-12345";

    private readonly Mailbox _mails = new();
    private readonly Clock _clock = new();
    private readonly RecordingCache _cache = new();

    // ---- Invitation ----

    [Fact]
    public async Task Create_WithoutATemporaryPassword_InvitesTheUserWhoSetsTheirOwn()
    {
        var email = NewEmail();

        var created = await AsAdminAsync(s => s.CreateAsync(NewUser(email), default));

        Assert.True(created.InvitationSent);
        Assert.True(created.IsInvitationPending);
        var mail = Assert.Single(_mails.Sent);
        Assert.Equal(email, mail.ToAddress);
        Assert.Contains("https://specta.example/set-password#", mail.Text);
        var token = TokenIn(mail);

        // The link itself is not in the database.
        var saved = await ReadAsync(created.Id);
        Assert.Equal(PasswordLinkRules.Hash(token), saved.PasswordLinkHash);
        Assert.NotEqual(string.Empty, saved.PasswordHash);

        var link = await LinksAsync(s => s.GetAsync(token, default));
        Assert.Equal(("Deniz <b>Aydın</b>", email, true, "Ithinka"), (link.FullName, link.Email, link.IsInvitation, link.CompanyName));

        await SetAsync(token);

        saved = await ReadAsync(created.Id);
        Assert.False(saved.IsInvitationPending);
        Assert.False(saved.MustChangePassword);
        await using var scope = database.CreateScope();
        Assert.True(scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Verify(saved.PasswordHash, Password));
    }

    [Fact]
    public async Task Create_NamesAreEncodedInTheMail()
    {
        await AsAdminAsync(s => s.CreateAsync(NewUser(NewEmail()), default));

        Assert.DoesNotContain("<b>Aydın", _mails.Sent[0].Html);
        Assert.Contains("&lt;b&gt;Ayd", _mails.Sent[0].Html);
    }

    [Fact]
    public async Task Create_MailCannotBeSent_KeepsTheUserInvitedAndSaysSo()
    {
        _mails.Fails = true;

        var created = await AsAdminAsync(s => s.CreateAsync(NewUser(NewEmail()), default));

        Assert.False(created.InvitationSent);
        Assert.True((await ReadAsync(created.Id)).IsInvitationPending);
        await Assert.ThrowsAsync<ServiceUnavailableException>(() => SendAgainAsync(created.Id));

        _mails.Fails = false;
        await SendAgainAsync(created.Id);
        await SetAsync(TokenIn(_mails.Sent[^1]));
    }

    [Theory]
    [InlineData(false, "biri@gmail.com", "E-posta gönderimi kurulu değil; geçici parola verin.")]
    [InlineData(true, "biri@isdlc.local", "Bu adrese e-posta gönderilemez; geçici parola verin.")]
    public async Task Create_MailCannotReachThem_AsksForATemporaryPassword(bool enabled, string email, string message)
    {
        _mails.IsEnabled = enabled;

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => AsAdminAsync(s => s.CreateAsync(NewUser(email), default)));

        Assert.Equal(message, error.Message);
        await using var scope = database.CreateScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().Users.AnyAsync(u => u.Email == email));
    }

    [Fact]
    public async Task Create_WithATemporaryPassword_SendsNothing()
    {
        var request = NewUser(NewEmail());
        request.TemporaryPassword = Password;

        var created = await AsAdminAsync(s => s.CreateAsync(request, default));

        Assert.Null(created.InvitationSent);
        Assert.True(created.MustChangePassword);
        Assert.False(created.IsInvitationPending);
        Assert.Empty(_mails.Sent);
    }

    [Fact]
    public async Task SendAgain_TheEarlierLinkStopsWorking()
    {
        var created = await AsAdminAsync(s => s.CreateAsync(NewUser(NewEmail()), default));

        await SendAgainAsync(created.Id);

        await AssertInvalidAsync(TokenIn(_mails.Sent[0]));
        await SetAsync(TokenIn(_mails.Sent[1]));
    }

    [Fact]
    public async Task SendAgain_NotAnAdministratorOrAnotherCompany_IsRefused()
    {
        var user = await UserAsync();
        await Assert.ThrowsAsync<ForbiddenException>(() => AsAdminAsync(Send(user.Id), isTenantAdmin: false));
        await Assert.ThrowsAsync<NotFoundException>(() => AsAdminAsync(Send(user.Id), tenantId: database.DenemeId));
        Assert.Empty(_mails.Sent);
    }

    [Fact]
    public async Task CreateTenant_WithoutATemporaryPassword_InvitesItsAdministrator()
    {
        var email = NewEmail();
        await using var scope = database.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ITenantContext>();
        context.Use(null);
        var service = new TenantService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(1, isPlatformAdmin: true), context,
            scope.ServiceProvider.GetRequiredService<IPasswordHasher>(), _clock, Links(scope));

        var tenant = await service.CreateAsync(new CreateTenantDto
        {
            Code = $"davet-{Guid.NewGuid():N}"[..20], Name = "Davet A.Ş.",
            Admin = new TenantAdminDto { FullName = "Deniz Aydın", Email = email },
        }, default);

        Assert.True(tenant.InvitationSent);
        var link = await LinksAsync(s => s.GetAsync(TokenIn(_mails.Sent[0]), default));
        Assert.Equal((email, "Davet A.Ş."), (link.Email, link.CompanyName));
    }

    // ---- The link ----

    [Fact]
    public async Task SetPassword_WorksOnceAndEndsOpenSessions()
    {
        var user = await UserAsync();
        await LinksAsync(s => s.RequestAsync(user.Email, default));
        var token = TokenIn(_mails.Sent[0]);

        await SetAsync(token);

        Assert.NotEqual(user.SecurityStamp, (await ReadAsync(user.Id)).SecurityStamp);
        Assert.Equal([(user.Id, (int?)Tenant.IthinkaId)], _cache.Forgotten);
        await AssertInvalidAsync(token);
    }

    [Theory]
    [InlineData(true, 7 * 24 * 60)]
    [InlineData(false, 60)]
    public async Task Link_ExpiresAfterItsTime(bool invitation, int minutes)
    {
        if (invitation)
        {
            await AsAdminAsync(s => s.CreateAsync(NewUser(NewEmail()), default));
        }
        else
        {
            var user = await UserAsync();
            await LinksAsync(s => s.RequestAsync(user.Email, default));
        }

        var token = TokenIn(_mails.Sent[0]);

        _clock.Advance(TimeSpan.FromMinutes(minutes - 1));
        await LinksAsync(s => s.GetAsync(token, default));
        _clock.Advance(TimeSpan.FromMinutes(1));
        await AssertInvalidAsync(token);
    }

    [Fact]
    public async Task Link_OfADeactivatedUser_IsInvalid()
    {
        var user = await UserAsync();
        await LinksAsync(s => s.RequestAsync(user.Email, default));
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            (await db.Users.SingleAsync(u => u.Id == user.Id)).IsActive = false;
            await db.SaveChangesAsync();
        }

        await AssertInvalidAsync(TokenIn(_mails.Sent[0]));
    }

    [Fact]
    public Task Link_Unknown_IsInvalid() => AssertInvalidAsync(PasswordLinkRules.NewToken());

    // ---- "Parolamı unuttum" ----

    [Fact]
    public async Task Request_UnknownInactiveOrUnreachable_AnswersTheSameAndSendsNothing()
    {
        var inactive = await UserAsync(isActive: false);
        var ofInactiveCompany = await UserAsync(tenantId: database.InactiveTenantId);

        foreach (var email in new[] { NewEmail(), inactive.Email, ofInactiveCompany.Email, "elif.yilmaz@isdlc.local" })
        {
            await LinksAsync(s => s.RequestAsync(email, default));
        }

        Assert.Empty(_mails.Sent);
    }

    [Fact]
    public async Task Request_SeveralTimes_SendsOneMailEveryTwoMinutes()
    {
        var user = await UserAsync();

        await LinksAsync(s => s.RequestAsync(user.Email, default));
        await LinksAsync(s => s.RequestAsync(user.Email, default));
        Assert.Single(_mails.Sent);

        _clock.Advance(TimeSpan.FromMinutes(3));
        await LinksAsync(s => s.RequestAsync(user.Email, default));
        Assert.Equal(2, _mails.Sent.Count);
    }

    [Fact]
    public async Task Request_UserOfAnotherCompany_GetsTheirLink()
    {
        var user = await UserAsync(tenantId: database.DenemeId);

        await LinksAsync(s => s.RequestAsync($" {user.Email.ToUpperInvariant()} ", default));
        await SetAsync(TokenIn(Assert.Single(_mails.Sent)));
    }

    // ---- Helpers ----

    private static string NewEmail() => $"kisi.{Guid.NewGuid():N}@ornek-sirket.com";

    private static CreateUserDto NewUser(string email) => new() { FullName = "Deniz <b>Aydın</b>", Email = email };

    private static string TokenIn(EmailMessage mail) => mail.Text.Split("set-password#")[1].Split('\n')[0];

    private PasswordLinkService Links(AsyncServiceScope scope) => new(
        scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
        scope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
        _mails, _cache, new PublicUrl("https://specta.example/"), _clock);

    /// <summary>As the API runs it for someone not signed in: no company in the scope.</summary>
    private async Task<T> LinksAsync<T>(Func<IPasswordLinkService, Task<T>> action)
    {
        await using var scope = database.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(null);
        return await action(Links(scope));
    }

    private Task<int> LinksAsync(Func<IPasswordLinkService, Task> action) => LinksAsync(async s =>
    {
        await action(s);
        return 0;
    });

    private Task<int> SetAsync(string token) =>
        LinksAsync(s => s.SetPasswordAsync(new SetPasswordDto { Token = token, NewPassword = Password }, default));

    private async Task AssertInvalidAsync(string token)
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => LinksAsync(s => s.GetAsync(token, default)));
        Assert.Equal(PasswordLinkService.InvalidLinkMessage, error.Message);
        await Assert.ThrowsAsync<BusinessRuleException>(() => SetAsync(token));
    }

    private async Task<T> AsAdminAsync<T>(
        Func<IUserAdminService, Task<T>> action, bool isTenantAdmin = true, int tenantId = Tenant.IthinkaId)
    {
        await using var scope = database.CreateScope(tenantId);
        return await action(new UserAdminService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(1, tenantId, isTenantAdmin),
            scope.ServiceProvider.GetRequiredService<IPasswordHasher>(), _cache, _clock, Links(scope)));
    }

    private static Func<IUserAdminService, Task<int>> Send(int userId) => async s =>
    {
        await s.SendPasswordLinkAsync(userId, default);
        return 0;
    };

    private Task<int> SendAgainAsync(int userId) => AsAdminAsync(Send(userId));

    /// <summary>A user with a real-looking address; TestUsers gives @isdlc.local, which never gets mail.</summary>
    private async Task<User> UserAsync(bool isActive = true, int? tenantId = null)
    {
        var user = await TestUsers.CreateAsync(database, "Eski-Parola-12345", isActive: isActive, tenantId: tenantId);
        await using var scope = database.CreateScope(tenantId ?? Tenant.IthinkaId);
        var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
        var saved = await db.Users.SingleAsync(u => u.Id == user.Id);
        saved.Email = NewEmail();
        await db.SaveChangesAsync();
        return saved;
    }

    private async Task<User> ReadAsync(int userId)
    {
        await using var scope = database.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == userId);
    }

    private sealed class Mailbox : IEmailSender
    {
        public bool IsEnabled { get; set; } = true;

        public bool Fails { get; set; }

        public List<EmailMessage> Sent { get; } = [];

        public Task<bool> TrySendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            if (!Fails)
            {
                Sent.Add(message);
            }

            return Task.FromResult(!Fails);
        }

        public void SendInBackground(EmailMessage message) => Sent.Add(message);
    }

    private sealed class RecordingCache : IAccountStatusCache
    {
        public List<(int UserId, int? TenantId)> Forgotten { get; } = [];

        public void Forget(int userId, int? tenantId) => Forgotten.Add((userId, tenantId));
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan time) => _now += time;
    }
}
