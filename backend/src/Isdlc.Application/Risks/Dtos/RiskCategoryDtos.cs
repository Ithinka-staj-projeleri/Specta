using System.ComponentModel.DataAnnotations;
using Isdlc.Domain.Risks;

namespace Isdlc.Application.Risks.Dtos;

public record RiskCategoryDto(int Id, string Name, bool IsActive);

/// <summary>POST /risk-categories.</summary>
public record CreateRiskCategoryDto
{
    [Required(ErrorMessage = "Kategori adı zorunludur.")]
    [MaxLength(RiskCategory.MaxNameLength, ErrorMessage = "Kategori adı en fazla 50 karakter olabilir.")]
    public string? Name { get; init; }
}

/// <summary>PUT /risk-categories/{id} — the name plus whether the category is active.</summary>
public record UpdateRiskCategoryDto : CreateRiskCategoryDto
{
    [Required(ErrorMessage = "Aktiflik belirtilmelidir.")]
    public bool? IsActive { get; init; }
}
