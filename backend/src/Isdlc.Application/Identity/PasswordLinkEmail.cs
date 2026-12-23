using System.Net;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Identity;

namespace Isdlc.Application.Identity;

/// <summary>The two mails that carry a password link: the invitation and "Parolamı unuttum".</summary>
public static class PasswordLinkEmail
{
    public static EmailMessage Invitation(User user, string? companyName, string link)
    {
        var place = companyName is null ? "Specta'ya" : $"Specta'da {companyName} çalışma alanına";
        return Build(
            user, companyName is null ? "Specta'ya davet edildiniz" : $"{companyName} sizi Specta'ya davet etti",
            $"{place} davet edildiniz. Başlamak için parolanızı belirleyin.",
            "Parolamı belirle", link,
            $"Bağlantı {PasswordLinkRules.InvitationLifetime.Days} gün geçerlidir ve bir kez kullanılır. "
            + "Bu daveti beklemiyorsanız e-postayı yok sayabilirsiniz.");
    }

    public static EmailMessage Reset(User user, string link) => Build(
        user, "Specta parolanızı yenileyin",
        "Specta hesabınız için yeni parola belirleme isteği aldık.",
        "Yeni parola belirle", link,
        "Bağlantı 1 saat geçerlidir ve bir kez kullanılır. Bu isteği siz yapmadıysanız e-postayı yok sayın; parolanız değişmez.");

    private static EmailMessage Build(User user, string subject, string intro, string button, string link, string footer)
    {
        // Names are typed by people: encoded, so they stay text in the mail.
        var html = $"""
            <!DOCTYPE html>
            <html lang="tr">
            <body style="margin:0;padding:24px;background:#f3f5f5;font-family:Segoe UI,Arial,sans-serif;color:#1c1d1d">
              <div style="max-width:480px;margin:0 auto;padding:28px;background:#ffffff;border-radius:12px">
                <p style="margin:0 0 20px;font-size:20px;font-weight:600;color:#17695c">Specta</p>
                <p>Merhaba {WebUtility.HtmlEncode(user.FullName)},</p>
                <p>{WebUtility.HtmlEncode(intro)}</p>
                <p style="margin:24px 0"><a href="{WebUtility.HtmlEncode(link)}" style="display:inline-block;padding:11px 18px;border-radius:8px;background:#17695c;color:#ffffff;text-decoration:none">{button}</a></p>
                <p style="font-size:13px;color:#5c6161">{WebUtility.HtmlEncode(footer)}</p>
                <p style="font-size:12px;color:#5c6161;word-break:break-all">Düğme çalışmazsa bu adresi tarayıcınıza yapıştırın:<br>{WebUtility.HtmlEncode(link)}</p>
              </div>
            </body>
            </html>
            """;
        var text = $"Merhaba {user.FullName},\n\n{intro}\n\n{button}: {link}\n\n{footer}\n";
        return new EmailMessage(user.FullName, user.Email, subject, text, html);
    }
}
