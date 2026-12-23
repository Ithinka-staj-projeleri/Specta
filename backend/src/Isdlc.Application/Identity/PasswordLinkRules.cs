using System.Security.Cryptography;
using System.Text;

namespace Isdlc.Application.Identity;

/// <summary>Rules of the e-mailed "set your password" links, without a database (docs/email-invitations.md).</summary>
public static class PasswordLinkRules
{
    public static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);
    public static readonly TimeSpan ResetLifetime = TimeSpan.FromHours(1);

    /// <summary>"Parolamı unuttum" sends one mail per user in this time, so nobody can fill a mailbox with them.</summary>
    public static readonly TimeSpan ResetInterval = TimeSpan.FromMinutes(2);

    /// <summary>Endings kept for tests and local networks (RFC 2606, RFC 6762): no mail ever arrives, e.g. the seed's @isdlc.local.</summary>
    private static readonly string[] UnreachableEndings = [".local", ".localhost", ".test", ".example", ".invalid"];

    /// <summary>256 random bits, safe in an address.</summary>
    public static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    /// <summary>What the database keeps: someone who reads the table cannot use the links. The token is random, so no salt is needed.</summary>
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public static bool CanReceiveMail(string email) =>
        !UnreachableEndings.Any(ending => email.Trim().EndsWith(ending, StringComparison.OrdinalIgnoreCase));
}
