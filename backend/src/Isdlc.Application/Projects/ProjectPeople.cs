using System.Linq.Expressions;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Projects;

/// <summary>
/// Who works on a project. People have no titles: a project has its assignees (Atananlar), and everyone with a work item
/// or an open issue in it works on it too. Used by the project list's person filter and the panel's "Benim projelerim".
/// </summary>
public static class ProjectPeople
{
    public const string InactiveUserMessage = "Seçilen kişi şirketin aktif bir kullanıcısı değil.";

    /// <summary>Assigned to the project, or with a work item or an open issue in it (finished or closed ones too).</summary>
    public static Expression<Func<Project, bool>> WorksOn(IApplicationDbContext dbContext, int userId) =>
        p => p.Assignees.Any(a => a.UserId == userId)
            || dbContext.WorkItemAssignees.Any(a => a.ProjectId == p.Id && a.UserId == userId)
            || dbContext.OpenIssues.Any(i => i.ProjectId == p.Id && i.OwnerUserId == userId);

    /// <summary>The people <see cref="WorksOn"/> counts for one project, seen from the user side (Mesajlar's project group).</summary>
    public static IQueryable<int> MemberIds(IApplicationDbContext dbContext, int projectId) =>
        dbContext.Users
            .Where(u => dbContext.ProjectAssignees.Any(a => a.ProjectId == projectId && a.UserId == u.Id)
                || dbContext.WorkItemAssignees.Any(a => a.ProjectId == projectId && a.UserId == u.Id)
                || dbContext.OpenIssues.Any(i => i.ProjectId == projectId && i.OwnerUserId == u.Id))
            .Select(u => u.Id);

    /// <summary>
    /// Makes the project's assignees exactly <paramref name="userIds"/> (Assignees must be loaded) and returns the people
    /// newly assigned. Only they are checked: active users of the company, otherwise 400 under <paramref name="field"/>;
    /// someone already assigned may stay after they are made inactive. Another company's user is not found.
    /// </summary>
    public static async Task<IReadOnlyList<int>> SetAssigneesAsync(
        IApplicationDbContext dbContext, Project project, IEnumerable<int>? userIds, string field,
        CancellationToken cancellationToken)
    {
        var wanted = userIds?.Distinct().ToList() ?? [];
        var added = wanted.Except(project.Assignees.Select(a => a.UserId)).ToList();

        if (added.Count > 0
            && await dbContext.Users.CountAsync(u => added.Contains(u.Id) && u.IsActive, cancellationToken) != added.Count)
        {
            throw new FieldValidationException(new Dictionary<string, string[]> { [field] = [InactiveUserMessage] });
        }

        foreach (var row in project.Assignees.Where(a => !wanted.Contains(a.UserId)).ToList())
        {
            project.Assignees.Remove(row);
            dbContext.ProjectAssignees.Remove(row);
        }

        foreach (var userId in added)
        {
            project.Assignees.Add(new ProjectAssignee { UserId = userId });
        }

        return added;
    }
}
