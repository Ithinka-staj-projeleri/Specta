using System.Linq.Expressions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Projects;

namespace Isdlc.Application.Projects;

/// <summary>
/// Who works on a project. People have no titles: a project has one owner (Sorumlu), and everyone with a work item or an
/// open issue in it works on it too. Used by the project list's person filter and the panel's "Benim projelerim".
/// </summary>
public static class ProjectPeople
{
    public const string InactiveOwnerMessage = "Seçilen kişi aktif bir kullanıcı değil.";

    /// <summary>The project's owner, or someone with a work item or an open issue in it (finished or closed ones too).</summary>
    public static Expression<Func<Project, bool>> WorksOn(IApplicationDbContext dbContext, int userId) =>
        p => p.OwnerId == userId
            || dbContext.WorkItemAssignees.Any(a => a.ProjectId == p.Id && a.UserId == userId)
            || dbContext.OpenIssues.Any(i => i.ProjectId == p.Id && i.OwnerUserId == userId);
}
