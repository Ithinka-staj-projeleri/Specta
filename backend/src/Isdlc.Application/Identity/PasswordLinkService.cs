using System.Security.Cryptography;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity.Dtos;
using Isdlc.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Identity;

public class PasswordLinkService(
    IApplicationDbContext db,
    IPasswordHasher passwordHasher,
    IEmailSender emailSender,
    IAccountStatusCache accountStatus,
    PublicUrl publicUrl,
    TimeProvider timeProvider) : IPasswordLinkService
{
    public const string InvalidLinkMessage = "Bağlantı geçersiz ya da süresi dolmuş. Yeni bir bağlantı isteyin.";

    public bool IsEnabled => emailSender.IsEnabled && !string.IsNullOrWhiteSpace(publicUrl.Value);

    public string Invite(User user)
    {
        RequireCanMail(user.Email);

        // Not left empty: UserPasswordSeeder gives the shared test password to users without one.
        user.PasswordHash = passwordHasher.Hash(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        user.MustChangePassword = false;
        user.IsInvitationPending = true;
        return NewLink(user);
    }

    public async Task<bool> TrySendAsync(User user, string token, CancellationToken cancellationToken) =>
        await emailSender.TrySendAsync(await MessageAsync(user, token, cancellationToken), cancellationToken);

    public async Task SendAgainAsync(User user, CancellationToken cancellationToken)
    {
        RequireCanMail(user.Email);
        if (!user.IsActive)
        {
            throw new BusinessRuleException("Pasif kullanıcıya bağlantı gönderilemez.");
        }

        var token = NewLink(user);
        await db.SaveChangesAsync(cancellationToken);
        if (!await TrySendAsync(user, token, cancellationToken))
        {
            throw new ServiceUnavailableException("E-posta gönderilemedi. Biraz sonra tekrar deneyin.");
        }
    }

    public async Task RequestAsync(string email, CancellationToken cancellationToken)
    {
        email = email.Trim();
        if (!IsEnabled || !PasswordLinkRules.CanReceiveMail(email))
        {
            return;
        }

        // tenant: nobody is signed in; the e-mail is unique across companies and gives the user, as at sign-in.
        var user = await db.Users.IgnoreQueryFilters().SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is null
            || !await CanSignInAsync(user, cancellationToken)
            || user.PasswordLinkSentAt > Now - PasswordLinkRules.ResetInterval)
        {
            return;
        }

        var token = NewLink(user);
        await db.SaveChangesAsync(cancellationToken);

        // Not awaited: waiting for the mail server only for real users would tell who they are.
        emailSender.SendInBackground(await MessageAsync(user, token, cancellationToken));
    }

    public async Task<PasswordLinkDto> GetAsync(string token, CancellationToken cancellationToken)
    {
        var user = await FindAsync(token, cancellationToken);
        return new PasswordLinkDto(user.FullName, user.Email, user.IsInvitationPending, await CompanyNameAsync(user, cancellationToken));
    }

    public async Task SetPasswordAsync(SetPasswordDto request, CancellationToken cancellationToken)
    {
        var user = await FindAsync(request.Token, cancellationToken);
        user.ReplacePassword(passwordHasher.Hash(request.NewPassword), mustChange: false);
        await db.SaveChangesAsync(cancellationToken);
        accountStatus.Forget(user.Id, user.TenantId);
    }

    private DateTime Now => timeProvider.GetUtcNow().UtcDateTime;

    /// <summary>A user has one link at a time: a new one replaces the earlier.</summary>
    private string NewLink(User user)
    {
        var token = PasswordLinkRules.NewToken();
        user.PasswordLinkHash = PasswordLinkRules.Hash(token);
        user.PasswordLinkSentAt = Now;
        user.PasswordLinkExpiresAt = Now
            + (user.IsInvitationPending ? PasswordLinkRules.InvitationLifetime : PasswordLinkRules.ResetLifetime);
        return token;
    }

    private async Task<User> FindAsync(string token, CancellationToken cancellationToken)
    {
        var hash = PasswordLinkRules.Hash(token);
        // tenant: nobody is signed in; the link itself, a random secret, gives the user.
        var user = await db.Users.IgnoreQueryFilters().SingleOrDefaultAsync(u => u.PasswordLinkHash == hash, cancellationToken);
        if (user is null || user.PasswordLinkExpiresAt <= Now || !await CanSignInAsync(user, cancellationToken))
        {
            throw new BusinessRuleException(InvalidLinkMessage);
        }

        return user;
    }

    private async Task<bool> CanSignInAsync(User user, CancellationToken cancellationToken) =>
        user.IsActive
        && (user.TenantId is not { } id || await db.Tenants.AnyAsync(t => t.Id == id && t.IsActive, cancellationToken));

    private async Task<string?> CompanyNameAsync(User user, CancellationToken cancellationToken) =>
        user.TenantId is not { } id
            ? null
            : await db.Tenants.Where(t => t.Id == id).Select(t => t.Name).SingleOrDefaultAsync(cancellationToken);

    private async Task<EmailMessage> MessageAsync(User user, string token, CancellationToken cancellationToken)
    {
        // After "#": the browser never sends that part to a server, so the token stays out of access logs.
        var link = $"{publicUrl.Value!.TrimEnd('/')}/set-password#{token}";
        return user.IsInvitationPending
            ? PasswordLinkEmail.Invitation(user, await CompanyNameAsync(user, cancellationToken), link)
            : PasswordLinkEmail.Reset(user, link);
    }

    private void RequireCanMail(string email)
    {
        if (!IsEnabled)
        {
            throw new BusinessRuleException("E-posta gönderimi kurulu değil; geçici parola verin.");
        }

        if (!PasswordLinkRules.CanReceiveMail(email))
        {
            throw new BusinessRuleException("Bu adrese e-posta gönderilemez; geçici parola verin.");
        }
    }
}
