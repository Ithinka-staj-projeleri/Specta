using Isdlc.Domain.Projects;

namespace Isdlc.Application.Common;

/// <summary>Turkish project status names for messages shown to the user.</summary>
public static class ProjectStatusNames
{
    public static string ToDisplayName(this ProjectStatus status) => status switch
    {
        ProjectStatus.Active => "Devam Ediyor",
        ProjectStatus.Closed => "Tamamlandı",
        ProjectStatus.Rejected => "Reddedildi",
        ProjectStatus.Postponed => "Ertelendi",
        ProjectStatus.UnderReview => "Değerlendirmede",
        ProjectStatus.Planned => "Planlandı",
        _ => status.ToString(),
    };
}
