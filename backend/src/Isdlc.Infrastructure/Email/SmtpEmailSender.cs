using Isdlc.Application.Common.Interfaces;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MimeKit;

namespace Isdlc.Infrastructure.Email;

/// <summary>Sends over SMTP with MailKit; one connection per message, since only a few are sent.</summary>
public class SmtpEmailSender(EmailOptions options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(20);

    public bool IsEnabled => options.IsConfigured;

    public async Task<bool> TrySendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (!IsEnabled)
        {
            return false;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            using var client = new SmtpClient();
            await client.ConnectAsync(options.Host!, options.Port, Security(), limit.Token);
            await client.AuthenticateAsync(options.UserName!, options.Password!, limit.Token);
            await client.SendAsync(new SendRequest(ToMime(message)), limit.Token);
            try
            {
                await client.DisconnectAsync(quit: true, limit.Token);
            }
            catch (Exception exception)
            {
                // The server already has the message.
                logger.LogDebug(exception, "The mail server closed the connection early.");
            }

            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Neither the address nor the message, which holds a sign-in link, is logged.
            logger.LogError(exception, "An e-mail could not be sent through {Host}:{Port}.", options.Host, options.Port);
            return false;
        }
    }

    public void SendInBackground(EmailMessage message) =>
        _ = Task.Run(() => TrySendAsync(message, CancellationToken.None));

    /// <summary>TLS is required, never "if the server offers it": the password would otherwise go in clear text.</summary>
    private SecureSocketOptions Security() =>
        !options.UseTls ? SecureSocketOptions.None
        : options.Port == 465 ? SecureSocketOptions.SslOnConnect
        : SecureSocketOptions.StartTls;

    private MimeMessage ToMime(EmailMessage message)
    {
        var mime = new MimeMessage { Subject = message.Subject };
        mime.From.Add(new MailboxAddress(
            options.FromName, string.IsNullOrWhiteSpace(options.FromAddress) ? options.UserName! : options.FromAddress));
        mime.To.Add(new MailboxAddress(message.ToName, message.ToAddress));
        mime.Body = new BodyBuilder { TextBody = message.Text, HtmlBody = message.Html }.ToMessageBody();
        return mime;
    }
}
