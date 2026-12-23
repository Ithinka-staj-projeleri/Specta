namespace Isdlc.Application.Common.Interfaces;

/// <summary>Sends e-mail from the app's own address (docs/email-invitations.md). Implemented over SMTP in Infrastructure.</summary>
public interface IEmailSender
{
    /// <summary>False until the mail account is given (Email:UserName, Email:Password): the screens then offer only temporary passwords.</summary>
    bool IsEnabled { get; }

    /// <summary>False when the mail server did not take the message; the reason is logged, never thrown.</summary>
    Task<bool> TrySendAsync(EmailMessage message, CancellationToken cancellationToken);

    /// <summary>
    /// Sends after the caller has gone on. For answers that must not take longer when the address is a user's
    /// ("Parolamı unuttum").
    /// </summary>
    void SendInBackground(EmailMessage message);
}

public record EmailMessage(string ToName, string ToAddress, string Subject, string Text, string Html);
