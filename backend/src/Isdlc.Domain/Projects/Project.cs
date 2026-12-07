using Isdlc.Domain.Common;
using Isdlc.Domain.Identity;

namespace Isdlc.Domain.Projects;

/// <summary>
/// A request and the project it turns into are the same record: a request is a project whose status is UnderReview
/// (Faz 8, karar 17). Its work is its milestones and work items (WorkItems).
/// </summary>
public class Project : AuditableEntity, IAudited, ITenantOwned
{
    public int Id { get; set; }

    public int TenantId { get; set; }

    /// <summary>
    /// Proje No, shown to users: a plain number kept as text, e.g. "14". Generated automatically
    /// (docs/projects-api.md → "Proje No").
    /// </summary>
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public RequestSource Source { get; set; }
    public RequestChannel RequestChannel { get; set; }

    /// <summary>What "Diğer" means; set only when RequestChannel is Other.</summary>
    public string? RequestChannelOther { get; set; }

    public RequestType RequestType { get; set; }

    /// <summary>Talep sahibi: the customer company or internal unit (no separate table in the MVP).</summary>
    public string CustomerName { get; set; } = string.Empty;

    /// <summary>Talebi ileten kişi: the person or title who passed the request on. Not a system user.</summary>
    public string RequesterName { get; set; } = string.Empty;

    /// <summary>E-mail or phone of the requester; free text.</summary>
    public string? RequesterContact { get; set; }

    public string? Notes { get; set; }

    /// <summary>
    /// Sorumlu: the one person who answers for the project (like Linear's lead), any active user of the company. People
    /// have no titles; who works on a project follows from its work items and open issues (ProjectPeople.WorksOn).
    /// </summary>
    public int? OwnerId { get; set; }
    public User? Owner { get; set; }

    /// <summary>1–3. Empty until the level is assessed.</summary>
    public int? Level { get; set; }

    /// <summary>Research time in days (1–30), applied together with the level from the level form. Empty until applied.</summary>
    public int? ResearchDays { get; set; }

    /// <summary>Set when the project is accepted.</summary>
    public ProjectPriority? Priority { get; set; }

    public ProjectStatus Status { get; set; } = ProjectStatus.UnderReview;

    /// <summary>Talep / proje or süreç iyileştirme önerisi (Faz 8, karar 16). Set when the record is opened; never changes.</summary>
    public ProjectKind Kind { get; set; } = ProjectKind.Request;

    /// <summary>
    /// Ek geliştirme: the project this add-on belongs to (a new software project). Empty for every other record.
    /// Set when the record is opened; never changes.
    /// </summary>
    public int? ParentProjectId { get; set; }
    public Project? ParentProject { get; set; }




    /// <summary>Talep tarihi: when the request came in. The talebi kayda alan person is CreatedById.</summary>
    public DateOnly RequestDate { get; set; }
    public DateOnly? DueDate { get; set; }

    /// <summary>
    /// The company's own fields (Faz 7 · A6), a JSON object by field key: {"butce-onayli":true,"sozlesme-no":"S-14"}.
    /// Empty when the record has no value. Kept as text so the audit log shows the old and new JSON as one field.
    /// Read and written only through CustomValues (Isdlc.Application/Projects).
    /// </summary>
    public string? CustomValues { get; set; }

    /// <summary>Concurrency token: a stale update fails instead of overwriting.</summary>
    public byte[] RowVersion { get; set; } = [];
}
