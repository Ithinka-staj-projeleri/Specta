using System.ComponentModel.DataAnnotations;
using Isdlc.Domain.WorkItems;

namespace Isdlc.Application.WorkItems.Dtos;

public record ProjectTemplateListItemDto(
    int Id, string Name, string? Description, bool IsActive, int MilestoneCount, int WorkItemCount);

public record ProjectTemplateDto(int Id, string Name, string? Description, bool IsActive, ProjectTemplateContentDto Content);

/// <summary>
/// What a template holds (docs/work-items.md → ProjectTemplate). Keys are valid only inside the template; the order is
/// the order of the lists. No assignees, due dates or statuses: those belong to a project.
/// </summary>
public record ProjectTemplateContentDto
{
    public List<TemplateMilestoneDto> Milestones { get; init; } = [];
    public List<TemplateWorkItemDto> WorkItems { get; init; } = [];
    public List<TemplateLinkDto> Links { get; init; } = [];
}

public record TemplateMilestoneDto
{
    [Required(ErrorMessage = "Anahtar zorunludur.")]
    [MaxLength(20, ErrorMessage = "Anahtar en fazla 20 karakter olabilir.")]
    public string? Key { get; init; }

    [Required(ErrorMessage = "Aşama adı zorunludur.")]
    [MaxLength(200, ErrorMessage = "Aşama adı en fazla 200 karakter olabilir.")]
    public string? Name { get; init; }

    [MaxLength(2000, ErrorMessage = "Açıklama en fazla 2000 karakter olabilir.")]
    public string? Description { get; init; }
}

public record TemplateWorkItemDto
{
    [Required(ErrorMessage = "Anahtar zorunludur.")]
    [MaxLength(20, ErrorMessage = "Anahtar en fazla 20 karakter olabilir.")]
    public string? Key { get; init; }

    /// <summary>null: the item has no milestone.</summary>
    [MaxLength(20, ErrorMessage = "Anahtar en fazla 20 karakter olabilir.")]
    public string? MilestoneKey { get; init; }

    [Required(ErrorMessage = "Başlık zorunludur.")]
    [MaxLength(300, ErrorMessage = "Başlık en fazla 300 karakter olabilir.")]
    public string? Title { get; init; }

    [MaxLength(10000, ErrorMessage = "Açıklama en fazla 10000 karakter olabilir.")]
    public string? Description { get; init; }

    public WorkItemPriority Priority { get; init; } = WorkItemPriority.None;

    public bool RequiresApproval { get; init; }

    public List<int> LabelIds { get; init; } = [];
}

/// <summary>The item with workItemKey waits for the one with waitsForKey.</summary>
public record TemplateLinkDto
{
    [Required(ErrorMessage = "Bekleyen görev seçilmelidir.")]
    public string? WorkItemKey { get; init; }

    [Required(ErrorMessage = "Beklenen görev seçilmelidir.")]
    public string? WaitsForKey { get; init; }
}

/// <summary>POST and PUT /project-templates. The flag is read only by PUT; a new template is active.</summary>
public record SaveProjectTemplateDto
{
    [Required(ErrorMessage = "Şablon adı zorunludur.")]
    [MaxLength(200, ErrorMessage = "Şablon adı en fazla 200 karakter olabilir.")]
    public string? Name { get; init; }

    [MaxLength(2000, ErrorMessage = "Açıklama en fazla 2000 karakter olabilir.")]
    public string? Description { get; init; }

    [Required(ErrorMessage = "Şablonun içeriği gönderilmelidir.")]
    public ProjectTemplateContentDto? Content { get; init; }

    public bool IsActive { get; init; } = true;
}

/// <summary>POST /project-templates/from-project/{projectId}: the new template's name; the content comes from the project.</summary>
public record TemplateFromProjectDto
{
    [Required(ErrorMessage = "Şablon adı zorunludur.")]
    [MaxLength(200, ErrorMessage = "Şablon adı en fazla 200 karakter olabilir.")]
    public string? Name { get; init; }

    [MaxLength(2000, ErrorMessage = "Açıklama en fazla 2000 karakter olabilir.")]
    public string? Description { get; init; }
}

/// <summary>
/// A page of an uploaded .eddx diagram (POST /project-templates/eddx/pages). Number is what the draft asks for;
/// StepCount counts the boxes joined by arrows, 0 for a cover or list page.
/// </summary>
public record EddxPageDto(int Number, string Name, int StepCount);
