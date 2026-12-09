using System.ComponentModel.DataAnnotations;
using Isdlc.Application.Common.Models;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Requirements;

namespace Isdlc.Application.Requirements.Dtos;

public record RequirementListItemDto(
    int Id,
    string Code,
    int? TypeId,
    string? TypeName,
    string Title,
    RequirementPriority Priority,
    RequirementStatus Status,
    RequirementProgressDto Progress);

/// <summary>
/// The work items done for a requirement: how many count (canceled and duplicate ones do not) and how many of them are
/// done. Never stored.
/// </summary>
public record RequirementProgressDto(int Total, int Done);

public record RequirementDto(
    int Id,
    int ProjectId,
    string Code,
    int? TypeId,
    string? TypeName,
    string Title,
    string? Description,
    string? AcceptanceCriteria,
    RequirementPriority Priority,
    RequirementStatus Status,
    UserSummaryDto CreatedBy,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    RequirementProgressDto Progress,
    IReadOnlyList<WorkItemLinkDto> WorkItems);

/// <summary>List filters, all optional: ?status=Approved&amp;typeId=3&amp;priority=MustHave&amp;search=mobil&amp;withoutWorkItems=true</summary>
public record RequirementFilter
{
    public RequirementStatus? Status { get; init; }
    public int? TypeId { get; init; }
    public RequirementPriority? Priority { get; init; }

    /// <summary>Text in the code or the title.</summary>
    public string? Search { get; init; }

    /// <summary>Only requirements not turned into work yet: no work item, or only canceled and duplicate ones.</summary>
    public bool WithoutWorkItems { get; init; }
}

/// <summary>POST .../requirements — a new record always starts as Draft.</summary>
public record CreateRequirementDto
{
    /// <summary>One of the company's requirement types; optional. A newly chosen type must be active.</summary>
    public int? TypeId { get; init; }

    [Required(ErrorMessage = "Başlık zorunludur.")]
    [MaxLength(300, ErrorMessage = "Başlık en fazla 300 karakter olabilir.")]
    public string? Title { get; init; }

    [MaxLength(4000, ErrorMessage = "Açıklama en fazla 4000 karakter olabilir.")]
    public string? Description { get; init; }

    [MaxLength(4000, ErrorMessage = "Kabul ölçütleri en fazla 4000 karakter olabilir.")]
    public string? AcceptanceCriteria { get; init; }

    // Nullable so a missing value is an error instead of silently becoming the enum's first value.
    [Required(ErrorMessage = "Öncelik zorunludur.")]
    public RequirementPriority? Priority { get; init; }
}

/// <summary>PUT .../requirements/{id} — same fields as create; the status is changed separately.</summary>
public record UpdateRequirementDto : CreateRequirementDto;

/// <summary>PUT .../requirements/{id}/status</summary>
public record UpdateRequirementStatusDto
{
    [Required(ErrorMessage = "Durum zorunludur.")]
    public RequirementStatus? Status { get; init; }
}
