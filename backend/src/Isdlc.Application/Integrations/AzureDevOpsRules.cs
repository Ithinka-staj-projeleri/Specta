using System.Text.RegularExpressions;
using Isdlc.Domain.Integrations;

namespace Isdlc.Application.Integrations;

/// <summary>Pure rules of the Azure DevOps connection, tested without a database. Contract: docs/azure-devops.md → 8, 11.</summary>
public static partial class AzureDevOpsRules
{
    public const string InvalidOrganizationUrl =
        "Adres https://dev.azure.com/kurum ya da https://kurum.visualstudio.com biçiminde olmalı.";

    public const string TokenRequired = "Erişim anahtarı zorunludur.";
    public const string TokenUnreadable = "Erişim anahtarı okunamadı; yeniden girin.";
    public const string TokenRefused = "Azure DevOps bu anahtarı kabul etmedi; anahtarı ve izinlerini kontrol edin.";
    public const string OrganizationNotFound = "Azure DevOps organizasyonu bulunamadı.";
    public const string Unavailable = "Azure DevOps'a şu anda ulaşılamıyor.";

    // The organization name: letters, digits and hyphens, 1–50 characters. Nothing else may follow the host or the path,
    // so a request can never go to another host (dev.azure.com.example.com, an internal server).
    [GeneratedRegex(@"^https://dev\.azure\.com/(?<org>[A-Za-z0-9-]{1,50})/?$", RegexOptions.IgnoreCase)]
    private static partial Regex DevAzureUrl();

    [GeneratedRegex(@"^https://(?<org>[A-Za-z0-9-]{1,50})\.visualstudio\.com/?$", RegexOptions.IgnoreCase)]
    private static partial Regex VisualStudioUrl();

    /// <summary>
    /// The address in its saved form (lower-case host, no trailing slash, the organization as written), or null when it is
    /// not an Azure DevOps cloud organization.
    /// </summary>
    public static string? NormalizeOrganizationUrl(string? url)
    {
        var value = url?.Trim() ?? string.Empty;

        var match = DevAzureUrl().Match(value);
        if (match.Success)
        {
            return $"https://dev.azure.com/{match.Groups["org"].Value}";
        }

        match = VisualStudioUrl().Match(value);
        return match.Success ? $"https://{match.Groups["org"].Value.ToLowerInvariant()}.visualstudio.com" : null;
    }

    /// <summary>The last four characters, shown as "…a1b2"; the whole token if it is shorter.</summary>
    public static string TokenHint(string token) =>
        token.Length <= AzureDevOpsConnection.TokenHintLength
            ? token
            : token[^AzureDevOpsConnection.TokenHintLength..];

    /// <summary>The message the settings screen shows for a failed check, and the field it belongs to.</summary>
    public static (string Field, string Message)? CheckError(AzureDevOpsCheckResult result) => result switch
    {
        AzureDevOpsCheckResult.Ok => null,
        AzureDevOpsCheckResult.Unauthorized => ("token", TokenRefused),
        AzureDevOpsCheckResult.NotFound => ("organizationUrl", OrganizationNotFound),
        _ => (string.Empty, Unavailable),
    };
}
