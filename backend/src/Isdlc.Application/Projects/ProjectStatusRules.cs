using Isdlc.Application.Identity;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;

namespace Isdlc.Application.Projects;

/// <summary>
/// Pure rules for a project's status (Faz 8, kararlar 17, 17a, 17b): its category, which statuses take records, and who
/// may move a project between statuses. No database access, so every transition is unit tested directly.
/// Rules: docs/work-items.md → Projenin durumu, Kayıt yazılabilen proje.
/// A change on the status endpoint is checked in this order: the status endpoint may set it (400), then permission (403).
/// Not used by the flow yet: B8 moves the services onto these rules.
/// </summary>
public static class ProjectStatusRules
{
    public const string UseDecisionFormMessage = "Reddetmek ve ertelemek için Reddet ve Ertele düğmeleri kullanılır.";

    public const string NotOnHoldMessage = "Proje ertelenmiş ya da reddedilmiş değil.";

    public const string ResumeTargetMessage =
        "Proje yalnızca Değerlendirmede, Planlandı ya da Devam Ediyor durumuna geri alınabilir.";

    /// <summary>A new record starts here once the flow is removed (B8).</summary>
    public const ProjectStatus InitialStatus = ProjectStatus.UnderReview;

    public static ProjectStatusCategory CategoryOf(ProjectStatus status) => status switch
    {
        ProjectStatus.UnderReview => ProjectStatusCategory.Waiting,
        ProjectStatus.Planned or ProjectStatus.Postponed => ProjectStatusCategory.Planned,
        ProjectStatus.Active => ProjectStatusCategory.Started,
        ProjectStatus.Closed => ProjectStatusCategory.Completed,
        _ => ProjectStatusCategory.Canceled,
    };

    /// <summary>
    /// The open statuses: project records (work items, risks, open issues…) are added and changed only in these; the
    /// others are read only (docs/work-items.md → 3.5). An array so queries can use it (Contains).
    /// </summary>
    public static readonly ProjectStatus[] OpenStatuses = [ProjectStatus.UnderReview, ProjectStatus.Planned, ProjectStatus.Active];

    /// <summary>Statuses a project ends in; the dashboard counts the ones that ended this year.</summary>
    public static readonly ProjectStatus[] FinishedStatuses =
        [ProjectStatus.Closed, ProjectStatus.Lost, ProjectStatus.Rejected, ProjectStatus.Redirected];

    public static bool TakesRecords(ProjectStatus status) => OpenStatuses.Contains(status);

    /// <summary>Set only through a rejection or postponement decision (reject / postpone), never on the status endpoint.</summary>
    public static bool IsDecision(ProjectStatus status) => status is ProjectStatus.Rejected or ProjectStatus.Postponed;

    /// <summary>
    /// The permission needed to move a project from <paramref name="from"/> to <paramref name="to"/>; null when anyone may.
    /// Out of Rejected / Postponed: Approval. Into or out of Closed: Project Management. Into Rejected / Postponed: Approval
    /// (on the decision form). When both apply (Postponed → Closed), Approval is asked first.
    /// </summary>
    public static Permission? PermissionFor(ProjectStatus from, ProjectStatus to)
    {
        if (from == to)
        {
            return null;
        }

        if (IsDecision(from) || IsDecision(to))
        {
            return Permission.Approval;
        }

        return from == ProjectStatus.Closed || to == ProjectStatus.Closed ? Permission.ProjectManagement : null;
    }

    /// <summary>400 on the status endpoint: Rejected and Postponed are set only by the decision form. Null when allowed.</summary>
    public static string? WhyNotOnStatusEndpoint(ProjectStatus to) => IsDecision(to) ? UseDecisionFormMessage : null;

    /// <summary>403 when the user lacks the permission the change needs (karar 17b); null when they may.</summary>
    public static string? WhyCannotChangeStatus(ProjectStatus from, ProjectStatus to, UserAccess user) =>
        PermissionFor(from, to) is { } permission && !user.Has(permission)
            ? PermissionMessages.ForProjectStatus(permission, from, to, user.TenantAdmins)
            : null;

    /// <summary>
    /// 400 for "Geri al" (resume): the project must be Rejected or Postponed and go back to a status that takes records.
    /// The permission (Approval) is checked by <see cref="WhyCannotChangeStatus"/>.
    /// </summary>
    public static string? WhyCannotResume(ProjectStatus from, ProjectStatus to)
    {
        if (!IsDecision(from))
        {
            return NotOnHoldMessage;
        }

        return TakesRecords(to) ? null : ResumeTargetMessage;
    }
}
