using Isdlc.Application.Integrations;

namespace Isdlc.Application.Tests.Integrations;

/// <summary>Azure DevOps in memory: answers every check with Result and remembers what it was asked. Tests never call Azure.</summary>
public sealed class FakeAzureDevOpsClient(AzureDevOpsCheckResult result = AzureDevOpsCheckResult.Ok) : IAzureDevOpsClient
{
    public AzureDevOpsCheckResult Result { get; set; } = result;

    public List<(string OrganizationUrl, string Token)> Checks { get; } = [];

    public Task<AzureDevOpsCheckResult> CheckConnectionAsync(
        string organizationUrl, string token, CancellationToken cancellationToken)
    {
        Checks.Add((organizationUrl, token));
        return Task.FromResult(Result);
    }
}
