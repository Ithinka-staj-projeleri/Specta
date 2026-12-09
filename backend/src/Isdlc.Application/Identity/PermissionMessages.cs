using Isdlc.Application.Common;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;

namespace Isdlc.Application.Identity;

/// <summary>
/// What a user without the needed permission is told, and whom to ask (karar 2b). Pure, so every wording is tested
/// without a database. The same text goes to the screen (BlockedReason) and to the 403.
/// Contract: docs/work-items.md → Hata mesajları (Faz 8; the flow's step messages went with the flow in B8, B9).
/// </summary>
public static class PermissionMessages
{
    public static string ForNewRequest(IReadOnlyList<string> admins) =>
        $"Talep açmak için «{Permission.Analysis.ToDisplayName()}» yetkisi gerekir. {AskAdmins(admins)}";

    /// <summary>A work item marked "Onay gerekir" is moved to Done (Faz 8, karar 21).</summary>
    public static string ForCompletingWorkItem(IReadOnlyList<string> admins) =>
        $"Bu görevi tamamlamak için «{Permission.Approval.ToDisplayName()}» yetkisi gerekir. {AskAdmins(admins)}";

    public static string ForApprovalFlag(IReadOnlyList<string> admins) =>
        $"«Onay gerekir» işaretini değiştirmek için «{Permission.Approval.ToDisplayName()}» yetkisi gerekir. {AskAdmins(admins)}";

    /// <summary>Adding or removing a waiting link between work items (Faz 8, karar 7b).</summary>
    public static string ForWorkItemLinks(IReadOnlyList<string> admins) =>
        $"Görevler arasında bekleme bağlantısı kurmak ya da kaldırmak için «{Permission.ProjectManagement.ToDisplayName()}» yetkisi gerekir. {AskAdmins(admins)}";

    /// <summary>Adding, editing, ordering or deactivating a project's milestones (Faz 8, docs/work-items.md → 3.7).</summary>
    public static string ForMilestones(IReadOnlyList<string> admins) =>
        $"Aşama eklemek ve düzenlemek için «{Permission.ProjectManagement.ToDisplayName()}» yetkisi gerekir. {AskAdmins(admins)}";

    /// <summary>Linking a project to Azure DevOps or removing the link (Faz 9, docs/azure-devops.md → 7).</summary>
    public static string ForAzureDevOpsLink(IReadOnlyList<string> admins) =>
        $"Projeyi Azure DevOps'a bağlamak için «{Permission.ProjectManagement.ToDisplayName()}» yetkisi gerekir. {AskAdmins(admins)}";

    /// <summary>Moving a project into or out of a status that needs a permission (Faz 8, karar 17b).</summary>
    public static string ForProjectStatus(Permission permission, ProjectStatus from, ProjectStatus to, IReadOnlyList<string> admins) =>
        $"Projeyi «{from.ToDisplayName()}» durumundan «{to.ToDisplayName()}» durumuna almak için «{permission.ToDisplayName()}» yetkisi gerekir. {AskAdmins(admins)}";

    /// <summary>"Şirket yöneticinizden isteyin: Deniz Aydın, Mert Kaya." — without names when the company has none.</summary>
    public static string AskAdmins(IReadOnlyList<string> admins) =>
        admins.Count == 0 ? "Şirket yöneticinizden isteyin." : $"Şirket yöneticinizden isteyin: {string.Join(", ", admins)}.";
}
