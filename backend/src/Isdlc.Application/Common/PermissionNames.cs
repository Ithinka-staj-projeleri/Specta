using Isdlc.Domain.Identity;

namespace Isdlc.Application.Common;

/// <summary>Turkish permission names, the only place they are written (Faz 8 · B9, docs/work-items.md → Açık konular 3).</summary>
public static class PermissionNames
{
    public static string ToDisplayName(this Permission permission) => permission switch
    {
        Permission.Analysis => "Talep Açma",
        Permission.ProjectManagement => "Proje Yönetimi",
        Permission.Approval => "Onay",
        _ => permission.ToString(),
    };
}
