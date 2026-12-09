using System.ComponentModel.DataAnnotations;
using Isdlc.Domain.Integrations;

namespace Isdlc.Application.Integrations.Dtos;

/// <summary>Who saved the connection; the background synchronization writes as this user.</summary>
public record AzureDevOpsActorDto(int Id, string FullName);

/// <summary>
/// GET and PUT /integrations/azure-devops. The token itself is never part of it; only its last four characters.
/// Connected is false (and the rest empty) when the company has no connection yet.
/// </summary>
public record AzureDevOpsConnectionDto(
    bool Connected,
    string? OrganizationUrl,
    string? TokenHint,
    bool IsActive,
    DateTime? LastCheckedAt,
    string? LastError,
    AzureDevOpsActorDto? Actor)
{
    public static readonly AzureDevOpsConnectionDto None = new(false, null, null, false, null, null, null);
}

/// <summary>PUT /integrations/azure-devops. An empty token keeps the saved one; the first save needs one.</summary>
public class SaveAzureDevOpsConnectionDto
{
    [Required(ErrorMessage = "Organizasyon adresi zorunludur.")]
    [MaxLength(AzureDevOpsConnection.OrganizationUrlMaxLength)]
    public string? OrganizationUrl { get; set; }

    [MaxLength(500)]
    public string? Token { get; set; }

    [Required(ErrorMessage = "Bağlantının açık olup olmadığı belirtilmelidir.")]
    public bool? IsActive { get; set; }
}
