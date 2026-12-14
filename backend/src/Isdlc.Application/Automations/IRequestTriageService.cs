using Isdlc.Application.Automations.Dtos;

namespace Isdlc.Application.Automations;

/// <summary>The request triage's card (docs/automations.md → 4.1): see it, apply the type, close it, try again.</summary>
public interface IRequestTriageService
{
    /// <summary>The card; null when there is nothing to show. 404 for an unknown project.</summary>
    Task<RequestTriageDto?> GetAsync(int projectId, CancellationToken cancellationToken);

    /// <summary>Saves the suggested type on the request, as the signed-in person; the card closes.</summary>
    Task ApplyTypeAsync(int projectId, CancellationToken cancellationToken);

    /// <summary>Closes the card; nothing on the request changes.</summary>
    Task DismissAsync(int projectId, CancellationToken cancellationToken);

    /// <summary>A failed triage of a request under review starts again.</summary>
    Task<RequestTriageDto?> RetryAsync(int projectId, CancellationToken cancellationToken);
}
