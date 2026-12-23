using Isdlc.Application.Identity.Dtos;
using Isdlc.Domain.Identity;

namespace Isdlc.Application.Identity;

/// <summary>
/// The e-mailed, single-use links a person sets their own password with: the invitation of a new user and "Parolamı
/// unuttum". Contract: docs/email-invitations.md
/// </summary>
public interface IPasswordLinkService
{
    /// <summary>False: no mail account is set up, so users are opened with a temporary password only.</summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Makes a new, not yet saved user an invited one: nobody knows a password for them and the returned token is the
    /// only way in. 400 when mail is off or cannot reach the address. The caller saves, then calls TrySendAsync.
    /// </summary>
    string Invite(User user);

    /// <summary>Mails the link of a saved user. False when the mail could not be sent; the user stays invited.</summary>
    Task<bool> TrySendAsync(User user, string token, CancellationToken cancellationToken);

    /// <summary>
    /// The administrator sends a link again: the invitation while it is not accepted, otherwise a password link. The
    /// earlier link stops working; a password the user has goes on until they set a new one. 503 when it cannot be sent.
    /// </summary>
    Task SendAgainAsync(User user, CancellationToken cancellationToken);

    /// <summary>"Parolamı unuttum": never tells whether the address is a user's.</summary>
    Task RequestAsync(string email, CancellationToken cancellationToken);

    /// <summary>Whose link it is, for the page that sets the password. 400 when it is used, old or unknown.</summary>
    Task<PasswordLinkDto> GetAsync(string token, CancellationToken cancellationToken);

    /// <summary>Sets the password, uses the link up and ends the user's open sessions. The user then signs in.</summary>
    Task SetPasswordAsync(SetPasswordDto request, CancellationToken cancellationToken);
}

/// <summary>Where people open the app (App:PublicUrl). Links are built from it, never from the request's Host header, which the caller chooses.</summary>
public record PublicUrl(string? Value);
