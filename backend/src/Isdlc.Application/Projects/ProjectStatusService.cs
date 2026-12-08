using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Identity;
using Isdlc.Application.Notifications;
using Isdlc.Application.Projects.Dtos;
using Isdlc.Domain.Projects;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Projects;

/// <summary>
/// Moves a project between statuses (Faz 8, kararlar 17–17b). The rules are in ProjectStatusRules; this service loads
/// the project and the user's permissions, checks in the contract's order (400, then 403) and saves.
/// The project's owner is told about a rejection, a postponement and a take-back.
/// </summary>
public class ProjectStatusService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    INotificationService notifications,
    IProjectService projects) : IProjectStatusService
{
    public async Task<ProjectDto> ChangeStatusAsync(
        int projectId, ChangeProjectStatusDto request, CancellationToken cancellationToken)
    {
        var to = request.Status!.Value;
        if (ProjectStatusRules.WhyNotOnStatusEndpoint(to) is { } reason)
        {
            throw new BusinessRuleException(reason);
        }

        var project = await LoadAsync(projectId, cancellationToken);
        await EnsureAllowedAsync(project.Status, to, cancellationToken);

        project.Status = to;
        await dbContext.SaveChangesAsync(cancellationToken);
        return await projects.GetAsync(projectId, cancellationToken);
    }

    public async Task<ProjectDto> RejectAsync(int projectId, RejectProjectDto request, CancellationToken cancellationToken)
    {
        var project = await LoadAsync(projectId, cancellationToken);
        EnsureCanDecide(project.Status);
        await EnsureAllowedAsync(project.Status, ProjectStatus.Rejected, cancellationToken);

        dbContext.RequestDecisions.Add(NewDecision(project, RequestDecisionKind.Reject, request.Decision!, null));
        project.Status = ProjectStatus.Rejected;
        await dbContext.SaveChangesAsync(cancellationToken);

        await NotifyTeamAsync(project, $"{project.Code} · {project.Name} reddedildi.", cancellationToken);
        return await projects.GetAsync(projectId, cancellationToken);
    }

    public async Task<ProjectDto> PostponeAsync(
        int projectId, PostponeProjectDto request, CancellationToken cancellationToken)
    {
        var project = await LoadAsync(projectId, cancellationToken);
        EnsureCanDecide(project.Status);
        await EnsureAllowedAsync(project.Status, ProjectStatus.Postponed, cancellationToken);

        var decision = NewDecision(project, RequestDecisionKind.Postpone, request.Decision!, request.ReevaluationDate);
        dbContext.RequestDecisions.Add(decision);
        project.Status = ProjectStatus.Postponed;
        await dbContext.SaveChangesAsync(cancellationToken);

        await NotifyTeamAsync(project,
            $"{project.Code} · {project.Name} ertelendi; yeniden değerlendirme tarihi {decision.ReevaluationDate:dd.MM.yyyy}.",
            cancellationToken);
        return await projects.GetAsync(projectId, cancellationToken);
    }

    public async Task<ProjectDto> ResumeAsync(int projectId, ResumeProjectDto request, CancellationToken cancellationToken)
    {
        var project = await LoadAsync(projectId, cancellationToken);
        var to = request.Status ?? ProjectStatus.UnderReview;
        if (ProjectStatusRules.WhyCannotResume(project.Status, to) is { } reason)
        {
            throw new BusinessRuleException(reason);
        }
        await EnsureAllowedAsync(project.Status, to, cancellationToken);

        project.Status = to;
        await dbContext.SaveChangesAsync(cancellationToken);

        await NotifyTeamAsync(project,
            $"{project.Code} · {project.Name} yeniden değerlendirmeye alındı ({to.ToDisplayName()}).", cancellationToken);
        return await projects.GetAsync(projectId, cancellationToken);
    }

    public async Task<IReadOnlyList<RequestDecisionDto>> GetRequestDecisionsAsync(
        int projectId, CancellationToken cancellationToken)
    {
        await dbContext.GetProjectAsync(projectId, cancellationToken);

        // Newest first. Reasons are read as a list column, so the rows are mapped after loading.
        var decisions = await dbContext.RequestDecisions
            .AsNoTracking()
            .Where(d => d.ProjectId == projectId)
            .OrderByDescending(d => d.CreatedAt)
            .ThenByDescending(d => d.Id)
            .Select(d => new
            {
                d.Id, d.Decision, d.DecisionDate, d.DecidedBy, d.Reasons, d.ReasonOther, d.Explanation, d.ReevaluationDate,
                RecordedBy = dbContext.Users
                    .Where(u => u.Id == d.CreatedById)
                    .Select(u => new UserSummaryDto(u.Id, u.FullName))
                    .First(),
                d.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        return decisions
            .Select(d => new RequestDecisionDto(
                d.Id, d.Decision, d.DecisionDate, d.DecidedBy, d.Reasons, d.ReasonOther, d.Explanation,
                d.ReevaluationDate, d.RecordedBy, d.CreatedAt))
            .ToList();
    }

    private async Task<Project> LoadAsync(int projectId, CancellationToken cancellationToken) =>
        await dbContext.Projects.SingleOrDefaultAsync(p => p.Id == projectId, cancellationToken)
        ?? throw new NotFoundException("Proje bulunamadı.");

    /// <summary>A decision is about a project that is still open: one that takes records (409 otherwise).</summary>
    private static void EnsureCanDecide(ProjectStatus status)
    {
        if (!ProjectStatusRules.TakesRecords(status))
        {
            throw new ConflictException(
                $"Proje «{status.ToDisplayName()}» durumunda; reddetmek ya da ertelemek için önce geri alınmalıdır.");
        }
    }

    /// <summary>403 with the permission's name and the company's administrators when the user may not make the move.</summary>
    private async Task EnsureAllowedAsync(ProjectStatus from, ProjectStatus to, CancellationToken cancellationToken)
    {
        var user = await dbContext.LoadAccessAsync(currentUser.UserId, cancellationToken)
            ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");
        if (ProjectStatusRules.WhyCannotChangeStatus(from, to, user) is { } reason)
        {
            throw new ForbiddenException(reason);
        }
    }

    private static RequestDecision NewDecision(
        Project project, RequestDecisionKind kind, RequestDecisionFormDto form, DateOnly? reevaluationDate) => new()
    {
        ProjectId = project.Id,
        Decision = kind,
        DecisionDate = form.DecisionDate!.Value,
        DecidedBy = form.DecidedBy!.Trim(),
        Reasons = form.Reasons!.Distinct().ToList(),
        ReasonOther = form.Reasons!.Contains(DecisionReason.Other) ? form.ReasonOther?.Trim() : null,
        Explanation = form.Explanation!.Trim(),
        ReevaluationDate = reevaluationDate,
    };

    /// <summary>The project's assignees (Atananlar); nobody is told about their own action.</summary>
    private async Task NotifyTeamAsync(Project project, string message, CancellationToken cancellationToken)
    {
        var assignees = await dbContext.ProjectAssignees.AsNoTracking()
            .Where(a => a.ProjectId == project.Id)
            .Select(a => a.UserId)
            .ToListAsync(cancellationToken);
        if (assignees.Count > 0)
        {
            await notifications.NotifyUsersAsync(assignees, project.Id, message, cancellationToken);
        }
    }
}
