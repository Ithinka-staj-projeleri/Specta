using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Isdlc.Application.Common.Models;
using Isdlc.Domain.Projects;

namespace Isdlc.Application.Projects.Dtos;

/// <summary>The project an add-on belongs to.</summary>
public record ParentProjectDto(int Id, string Code, string Name);

/// <summary>How far the project's work items are: completed among those not canceled (Faz 8).</summary>
public record WorkItemProgressDto(int Total, int Completed);

/// <summary>One row of GET /api/v1/projects: only what the list screen shows.</summary>
public record ProjectListItemDto(
    int Id,
    string Code, // Proje No
    string Name,
    ParentProjectDto? ParentProject, // only for an add-on
    ProjectStatus Status,
    WorkItemProgressDto WorkItems,
    UserSummaryDto? Owner, // Sorumlu
    int? Level,
    ProjectPriority? Priority,
    DateTime CreatedAt,
    DateOnly? DueDate)
{
    /// <summary>Derived from the status; never stored (karar 17a).</summary>
    public ProjectStatusCategory StatusCategory => ProjectStatusRules.CategoryOf(Status);
}

/// <summary>
/// List filters, all optional: ?status=UnderReview&amp;status=Active&amp;search=portal&amp;personId=1.
/// The screen's Talepler tab asks for UnderReview, Aktif for Planned and Active (docs/work-items.md → 4.7).
/// </summary>
public record ProjectFilter
{
    public ProjectStatus[]? Status { get; init; }

    /// <summary>The exact Proje No, or text found in the project name.</summary>
    public string? Search { get; init; }

    /// <summary>
    /// The projects the person works on: their owner, or with a work item or an open issue of theirs (ProjectPeople.WorksOn).
    /// </summary>
    public int? PersonId { get; init; }

    /// <summary>Only the add-ons of this project (its "Ek Geliştirmeler" tab).</summary>
    public int? ParentProjectId { get; init; }

    /// <summary>
    /// true: only projects an add-on can be opened on (the request form's project list): requests that have been
    /// accepted (Planned, Active) or are closed, and are not add-ons themselves.
    /// </summary>
    public bool? AcceptsAddOns { get; init; }
}

/// <summary>GET /api/v1/projects/{projectId}. Contract: docs/projects-api.md</summary>
public record ProjectDto(
    int Id,
    string Code,
    string Name,
    string Description,
    ParentProjectDto? ParentProject, // only for an add-on
    RequestSource Source,
    ProjectKind Kind,
    ProjectStatus Status,
    UserSummaryDto? Owner, // Sorumlu
    int? Level,
    ProjectPriority? Priority,
    DateOnly? DueDate,
    UserSummaryDto CreatedBy, // talebi kayda alan
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    IReadOnlyDictionary<string, JsonElement> CustomValues) // the company's own fields by key (Faz 7 · A6); inactive ones too
{
    /// <summary>Derived from the status; never stored (karar 17a).</summary>
    public ProjectStatusCategory StatusCategory => ProjectStatusRules.CategoryOf(Status);
}

/// <summary>
/// POST /api/v1/projects — a new request always starts UnderReview (Değerlendirmede). The form is the same for every company:
/// name, description, owner and due date; anything else is the company's own fields (CustomValues).
/// Status, priority and level are not here: the status endpoints and Assessment own them.
/// </summary>
public record CreateProjectDto
{
    [Required(ErrorMessage = "Proje adı zorunludur.")]
    [MaxLength(200, ErrorMessage = "Proje adı en fazla 200 karakter olabilir.")]
    public string? Name { get; init; }

    [Required(ErrorMessage = "Açıklama zorunludur.")]
    [MaxLength(4000, ErrorMessage = "Açıklama en fazla 4000 karakter olabilir.")]
    public string? Description { get; init; }

    // Enums are nullable so a missing value is an error instead of silently becoming the first value.
    [Required(ErrorMessage = "Talep kaynağı zorunludur.")]
    public RequestSource? Source { get; init; }

    /// <summary>
    /// Ek geliştirme: the project the request belongs to; empty for a new project.
    /// Never changes after the request is opened (an update must send the same value).
    /// </summary>
    public int? ParentProjectId { get; init; }

    /// <summary>
    /// The company's project template the new project starts from (karar 15b): its milestones and work items are added
    /// with the project. Optional; read only when the project is created (an update ignores it).
    /// </summary>
    public int? TemplateId { get; init; }

    /// <summary>Sorumlu; optional, any active user of the company.</summary>
    public int? OwnerId { get; init; }

    public DateOnly? DueDate { get; init; }

    /// <summary>
    /// The company's own fields by key: {"butce-onayli": true}. Checked by the service against the active fields
    /// (400 "customValues.{key}"); keys that are not active fields are ignored. Inactive fields keep their saved value.
    /// </summary>
    public Dictionary<string, JsonElement>? CustomValues { get; init; }
}

/// <summary>
/// PUT /api/v1/projects/{projectId} — the same fields and rules as a new request.
/// Proje No, status, priority and level never change here.
/// </summary>
public record UpdateProjectDto : CreateProjectDto;
