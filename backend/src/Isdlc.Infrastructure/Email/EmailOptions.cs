namespace Isdlc.Infrastructure.Email;

/// <summary>
/// "Email" in configuration. The account and its password are secrets: user-secrets or environment variables, never
/// appsettings (README → E-posta).
/// </summary>
public class EmailOptions
{
    public string? Host { get; set; }

    /// <summary>587 (STARTTLS) or 465 (TLS from the start).</summary>
    public int Port { get; set; } = 587;

    public string? UserName { get; set; }

    /// <summary>For Gmail an app password, not the account's own.</summary>
    public string? Password { get; set; }

    /// <summary>The address written as the sender; empty: UserName.</summary>
    public string? FromAddress { get; set; }

    public string FromName { get; set; } = "Specta";

    /// <summary>Off only for a mail server on this computer: the password would travel unencrypted.</summary>
    public bool UseTls { get; set; } = true;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(UserName) && !string.IsNullOrWhiteSpace(Password);
}
