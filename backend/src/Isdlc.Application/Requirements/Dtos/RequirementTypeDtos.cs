using System.ComponentModel.DataAnnotations;
using Isdlc.Domain.Requirements;

namespace Isdlc.Application.Requirements.Dtos;

public record RequirementTypeDto(int Id, string Name, bool IsActive);

/// <summary>POST /requirement-types.</summary>
public record CreateRequirementTypeDto
{
    [Required(ErrorMessage = "Tür adı zorunludur.")]
    [MaxLength(RequirementType.MaxNameLength, ErrorMessage = "Tür adı en fazla 50 karakter olabilir.")]
    public string? Name { get; init; }
}

/// <summary>PUT /requirement-types/{id} — the name plus whether the type is active.</summary>
public record UpdateRequirementTypeDto : CreateRequirementTypeDto
{
    [Required(ErrorMessage = "Aktiflik belirtilmelidir.")]
    public bool? IsActive { get; init; }
}
