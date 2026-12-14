using Isdlc.Application.Agents;
using Isdlc.Application.Automations.Dtos;
using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Notifications;
using Isdlc.Application.Projects;
using Isdlc.Domain.Agents;
using Isdlc.Domain.Automations;
using Isdlc.Domain.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Isdlc.Application.Automations;

/// <summary>
/// "Talep ön değerlendirmesi" (docs/automations.md → 4.1): like Volobox's "Talep triyajı" playbook, but with a fixed task.
/// The assistant reads a new request and the company's other open requests and says one of three things; it changes
/// nothing on the request.
/// </summary>
public class RequestTriageService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    IAgentClient agents,
    INotificationService notifications,
    TimeProvider timeProvider,
    ILogger<RequestTriageService> logger) : IRequestTriageService, IAutomationHandler
{
    private readonly AgentGate _gate = new(dbContext, currentUser, logger);

    public AutomationKind Kind => AutomationKind.RequestTriage;

    // ---- The card ----

    public async Task<RequestTriageDto?> GetAsync(int projectId, CancellationToken cancellationToken)
    {
        var status = await ProjectStatusAsync(projectId, cancellationToken);
        var run = await RunOfAsync(projectId, tracked: false, cancellationToken);
        if (run is null)
        {
            return null;
        }

        var result = AutomationRules.Read<RequestTriageResult>(run.Result);
        if (!RequestTriageRules.IsShown(run, result))
        {
            return null;
        }

        var duplicateOf = result?.DuplicateOfProjectId is { } duplicateId
            ? await dbContext.Projects.AsNoTracking()
                .Where(p => p.Id == duplicateId)
                .Select(p => new AutomationRecordDto(p.Id, p.Code, p.Name))
                .SingleOrDefaultAsync(cancellationToken)
            : null;

        return new RequestTriageDto(
            run.Id,
            run.Status,
            result?.Outcome,
            result?.Message,
            result?.SuggestedType,
            duplicateOf,
            run.LastError,
            run.Status == AutomationRunStatus.Failed && AutomationRules.CanRetry(run.Kind, status),
            run.CreatedAt,
            run.CompletedAt);
    }

    public async Task ApplyTypeAsync(int projectId, CancellationToken cancellationToken)
    {
        var userId = RequireSignedIn();
        var project = await dbContext.Projects.SingleOrDefaultAsync(p => p.Id == projectId, cancellationToken)
            ?? throw new NotFoundException("Proje bulunamadı.");
        if (!ProjectStatusRules.TakesRecords(project.Status))
        {
            throw new ConflictException(ProjectAccess.NotWritableMessage);
        }

        var (run, result) = await ShownRunAsync(projectId, cancellationToken);
        if (result?.SuggestedType is not { } type)
        {
            throw new BusinessRuleException(RequestTriageRules.NothingToApplyMessage);
        }

        // Saved on the project like any edit: the audit log names the person, and RowVersion catches a change at the same time.
        project.Type = type;
        Resolve(run, AutomationRunResolution.Applied, userId);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DismissAsync(int projectId, CancellationToken cancellationToken)
    {
        var userId = RequireSignedIn();
        await ProjectStatusAsync(projectId, cancellationToken);
        var (run, _) = await ShownRunAsync(projectId, cancellationToken);
        Resolve(run, AutomationRunResolution.Dismissed, userId);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<RequestTriageDto?> RetryAsync(int projectId, CancellationToken cancellationToken)
    {
        RequireSignedIn();
        await ProjectStatusAsync(projectId, cancellationToken);
        var (run, _) = await ShownRunAsync(projectId, cancellationToken);
        await dbContext.RetryAsync(run, cancellationToken);
        return await GetAsync(projectId, cancellationToken);
    }

    // ---- The automation ----

    public async Task<int> QueueAsync(DateTime since, CancellationToken cancellationToken)
    {
        var projectIds = await dbContext.Projects.AsNoTracking()
            .Where(p => p.Status == ProjectStatus.UnderReview
                && p.CreatedAt >= since
                && !dbContext.AutomationRuns.Any(r => r.Kind == AutomationKind.RequestTriage && r.ProjectId == p.Id))
            .OrderBy(p => p.Id)
            .Select(p => p.Id)
            .ToListAsync(cancellationToken);
        if (projectIds.Count == 0)
        {
            return 0;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        dbContext.AutomationRuns.AddRange(projectIds.Select(id => new AutomationRun
        {
            Kind = AutomationKind.RequestTriage, ProjectId = id, CreatedAt = now,
        }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return projectIds.Count;
    }

    public async Task ExecuteAsync(AutomationRun run, CancellationToken cancellationToken)
    {
        var project = await dbContext.Projects
            .Include(p => p.Assignees)
            .SingleAsync(p => p.Id == run.ProjectId, cancellationToken);
        if (project.Status != ProjectStatus.UnderReview)
        {
            // Decided before the assistant got to it: there is nothing left to prepare.
            Complete(run, null, null);
            await dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        var model = await _gate.EnsureCompanyAllowsAsync(sendsText: true, cancellationToken);
        var others = await dbContext.Projects.AsNoTracking()
            .Where(p => p.Id != project.Id && ProjectStatusRules.OpenStatuses.Contains(p.Status))
            .OrderByDescending(p => p.CreatedAt)
            .Take(RequestTriageRules.MaxOthers)
            .Select(p => new OtherRequest(
                p.Id, p.Code, p.Name, p.Status, p.Description.Substring(0, RequestTriageRules.OtherDescriptionLength)))
            .ToListAsync(cancellationToken);
        var byCode = others.ToDictionary(p => p.Code);

        var answer = await _gate.TrackAsync(
            AiAssistant.RequestTriage, project.Id, model,
            () => agents.TriageRequestAsync(
                new RequestTriageAgentRequest(
                    new RequestTriageAgentItem(
                        project.Code, project.Name, project.Description, project.Type.ToString(),
                        project.Priority.ToString(), project.DueDate),
                    others.Select(o => new RequestTriageAgentOther(o.Code, o.Name, o.Description, o.Status.ToString())).ToList(),
                    model),
                cancellationToken),
            r => r.Usage,
            cancellationToken);

        // The service checks the same; checked again so the card never shows what the request cannot take.
        var outcome = RequestTriageRules.OutcomeOf(answer.Outcome) ?? RequestTriageOutcome.Ready;
        var duplicateOf = answer.DuplicateOf is { } code ? byCode.GetValueOrDefault(code) : null;
        var message = AutomationRules.Cut(answer.Message, RequestTriageRules.MaxMessageLength);
        if ((outcome == RequestTriageOutcome.Duplicate && duplicateOf is null)
            || (outcome == RequestTriageOutcome.MissingInfo && message.Length == 0))
        {
            outcome = RequestTriageOutcome.Ready;
            message = string.Empty;
        }

        var suggestedType = RequestTriageRules.SuggestedType(answer.SuggestedType, project.Type);
        var result = new RequestTriageResult(
            outcome,
            (outcome == RequestTriageOutcome.Ready && suggestedType is null) || message.Length == 0 ? null : message,
            suggestedType,
            outcome == RequestTriageOutcome.Duplicate ? duplicateOf!.Id : null);
        Complete(run, result, answer.ModelName);
        await dbContext.SaveChangesAsync(cancellationToken);

        var duplicate = outcome == RequestTriageOutcome.Duplicate ? duplicateOf : null;
        if (RequestTriageRules.NotificationFor(result, project, duplicate?.Code, duplicate?.Name) is { } text)
        {
            // The requester is who the triage speaks to; the assignees decide on the request.
            await notifications.NotifyFromAssistantAsync(
                project.Assignees.Select(a => a.UserId).Prepend(project.CreatedById).Distinct(), project.Id, text,
                cancellationToken);
        }
    }

    // ---- Helpers ----

    private sealed record OtherRequest(int Id, string Code, string Name, ProjectStatus Status, string Description);

    private int RequireSignedIn() =>
        currentUser.UserId ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");

    private async Task<ProjectStatus> ProjectStatusAsync(int projectId, CancellationToken cancellationToken) =>
        await dbContext.Projects.AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => (ProjectStatus?)p.Status)
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new NotFoundException("Proje bulunamadı.");

    private async Task<AutomationRun?> RunOfAsync(int projectId, bool tracked, CancellationToken cancellationToken)
    {
        var runs = dbContext.AutomationRuns.Where(r => r.Kind == AutomationKind.RequestTriage && r.ProjectId == projectId);
        return await (tracked ? runs : runs.AsNoTracking()).SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<(AutomationRun Run, RequestTriageResult? Result)> ShownRunAsync(
        int projectId, CancellationToken cancellationToken)
    {
        var run = await RunOfAsync(projectId, tracked: true, cancellationToken);
        var result = AutomationRules.Read<RequestTriageResult>(run?.Result);
        return run is not null && RequestTriageRules.IsShown(run, result)
            ? (run, result)
            : throw new NotFoundException(AutomationRules.NotFoundMessage);
    }

    private void Complete(AutomationRun run, RequestTriageResult? result, string? modelName)
    {
        run.Result = result is null ? null : AutomationRules.Write(result);
        run.ModelName = modelName is null ? null : AutomationRules.Cut(modelName, AutomationRun.MaxModelLength);
        run.LastError = null;
        run.Status = AutomationRunStatus.Done;
        run.CompletedAt = timeProvider.GetUtcNow().UtcDateTime;
    }

    private void Resolve(AutomationRun run, AutomationRunResolution resolution, int userId)
    {
        run.Resolution = resolution;
        run.ResolvedById = userId;
        run.ResolvedAt = timeProvider.GetUtcNow().UtcDateTime;
    }
}
