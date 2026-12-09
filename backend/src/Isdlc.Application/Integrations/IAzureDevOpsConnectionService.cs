using Isdlc.Application.Integrations.Dtos;

namespace Isdlc.Application.Integrations;

/// <summary>
/// The company's Azure DevOps connection, for the company administrator (403 for anyone else).
/// Contract: docs/azure-devops.md → 6.1.
/// </summary>
public interface IAzureDevOpsConnectionService
{
    Task<AzureDevOpsConnectionDto> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves the address, the token (an empty one keeps the saved token) and the switch. An active connection is checked with
    /// Azure first and is not saved when the check fails: 400 on the field at fault, 503 when Azure does not answer.
    /// </summary>
    Task<AzureDevOpsConnectionDto> SaveAsync(SaveAzureDevOpsConnectionDto request, CancellationToken cancellationToken);
}
