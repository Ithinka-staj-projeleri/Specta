namespace Isdlc.Application.Integrations;

/// <summary>What Azure DevOps said to a connection check.</summary>
public enum AzureDevOpsCheckResult
{
    Ok,

    /// <summary>The token was refused: wrong, expired or without the needed scopes (401, 403, or a redirect to sign-in).</summary>
    Unauthorized,

    /// <summary>No such organization.</summary>
    NotFound,

    /// <summary>No answer, a timeout or a server error.</summary>
    Unavailable,
}

/// <summary>
/// Calls the Azure DevOps REST API (api-version 7.1). Each call gets the company's organization and token; nothing is kept
/// between calls. Tests use a fake: they never call Azure. Contract: docs/azure-devops.md → 5, 8.
/// </summary>
public interface IAzureDevOpsClient
{
    /// <summary>Reads one project to see whether the organization exists and accepts the token.</summary>
    Task<AzureDevOpsCheckResult> CheckConnectionAsync(string organizationUrl, string token, CancellationToken cancellationToken);
}
