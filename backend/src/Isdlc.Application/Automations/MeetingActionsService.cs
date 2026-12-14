using Isdlc.Application.Agents;
using Isdlc.Application.Automations.Dtos;
using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Notifications;
using Isdlc.Application.OpenIssues;
using Isdlc.Application.Projects;
using Isdlc.Domain.Agents;
using Isdlc.Domain.Automations;
using Isdlc.Domain.Meetings;
using Isdlc.Domain.OpenIssues;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Isdlc.Application.Automations;

/// <summary>
/// "Tutanaktan karar ve aksiyon önerisi" (docs/automations.md → 4.2): minutes saved without open issues are read by the
/// meeting agent (the same one as the minutes form's button); its decisions and actions wait on the minutes until a person
/// adds or leaves out each one. The assistant creates nothing.
/// </summary>
public class MeetingActionsService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    IAgentClient agents,
    INotificationService notifications,
    TimeProvider timeProvider,
    ILogger<MeetingActionsService> logger) : IMeetingActionsService, IAutomationHandler
{
    private readonly AgentGate _gate = new(dbContext, currentUser, logger);

    public AutomationKind Kind => AutomationKind.MeetingActions;

    // ---- The card ----

    public async Task<MeetingActionsDto?> GetAsync(int projectId, int meetingId, CancellationToken cancellationToken)
    {
        var projectStatus = await MeetingProjectStatusAsync(projectId, meetingId, cancellationToken);
        var run = await RunOfAsync(projectId, meetingId, tracked: false, cancellationToken);
        if (run is null)
        {
            return null;
        }

        var result = AutomationRules.Read<MeetingActionsResult>(run.Result);
        if (!MeetingActionsRules.IsShown(run, result))
        {
            return null;
        }

        var items = result?.Items ?? [];
        var userIds = items.Where(i => i.OwnerUserId is not null).Select(i => i.OwnerUserId!.Value).Distinct().ToList();
        var users = await dbContext.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken);
        var issueIds = items.Where(i => i.OpenIssueId is not null).Select(i => i.OpenIssueId!.Value).ToList();
        var issues = await dbContext.OpenIssues.AsNoTracking()
            .Where(x => issueIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Code, cancellationToken);

        return new MeetingActionsDto(
            run.Id,
            run.Status,
            result?.Summary,
            items.Select(i => new MeetingActionItemDto(
                    i.Index,
                    i.Type,
                    i.Title,
                    i.Description,
                    i.OwnerUserId is { } ownerId
                        ? new MeetingActionOwnerDto(ownerId, users.GetValueOrDefault(ownerId, i.OwnerName ?? string.Empty))
                        : i.OwnerName is { } name ? new MeetingActionOwnerDto(null, name) : null,
                    i.DueDate,
                    i.Evidence,
                    i.Warnings,
                    i.State,
                    i.OpenIssueId is { } issueId && issues.TryGetValue(issueId, out var code)
                        ? new MeetingActionIssueDto(issueId, code)
                        : null))
                .ToList(),
            run.LastError,
            run.Status == AutomationRunStatus.Failed && AutomationRules.CanRetry(run.Kind, projectStatus),
            run.CreatedAt,
            run.CompletedAt);
    }

    public async Task<MeetingActionsDto?> AddItemAsync(
        int projectId, int meetingId, int index, CancellationToken cancellationToken)
    {
        var userId = RequireSignedIn();
        var project = await dbContext.GetWritableProjectAsync(projectId, cancellationToken);
        var meeting = await dbContext.Meetings.AsNoTracking()
            .SingleOrDefaultAsync(m => m.Id == meetingId && m.ProjectId == projectId, cancellationToken)
            ?? throw new NotFoundException("Tutanak bulunamadı.");
        var (run, result, item) = await PendingItemAsync(projectId, meetingId, index, cancellationToken);

        // Saved like an open issue added on the minutes form (MeetingService.CreateAsync): a decision is settled, so it is
        // closed and owned by whoever adds it; anything else needs one owner, and the person adding it is the fallback.
        var isDecision = item.Type == OpenIssueType.Decision;
        int? ownerUserId = isDecision || (item.OwnerUserId is null && item.OwnerName is null) ? userId : item.OwnerUserId;
        var ownerName = ownerUserId is null ? item.OwnerName : null;
        await dbContext.ValidateOwnerAsync(ownerUserId, ownerName, cancellationToken);

        var number = await dbContext.OpenIssues
            .Where(x => x.ProjectId == projectId)
            .Select(x => x.Code)
            .NextNumberAsync(cancellationToken);
        var issue = new OpenIssue
        {
            ProjectId = projectId,
            Code = OpenIssueRules.FormatCode(OpenIssueRules.CodePrefix, number),
            Type = item.Type,
            Title = item.Title,
            Description = item.Description,
            OwnerUserId = ownerUserId,
            OwnerName = ownerName,
            DueDate = isDecision ? meeting.Date : item.DueDate,
            SourceMeetingId = meetingId,
        };
        OpenIssueRules.ApplyStatus(
            issue, isDecision ? OpenIssueStatus.Closed : OpenIssueStatus.Open, timeProvider.GetUtcNow().UtcDateTime);
        dbContext.OpenIssues.Add(issue);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            if (await dbContext.OpenIssues.AsNoTracking()
                .AnyAsync(x => x.ProjectId == projectId && x.Code == issue.Code, CancellationToken.None))
            {
                throw new ConflictException("Kayıt numarası çakıştı. Lütfen tekrar deneyin.");
            }

            throw;
        }

        // The card is written after the open issue exists; a failure here leaves the suggestion to be added again.
        item.State = MeetingActionState.Added;
        item.OpenIssueId = issue.Id;
        run.Result = AutomationRules.Write(result);
        await dbContext.SaveChangesAsync(cancellationToken);

        await notifications.NotifyOwnerAsync(project, issue, previousOwnerUserId: null, userId, cancellationToken);
        return await GetAsync(projectId, meetingId, cancellationToken);
    }

    public async Task<MeetingActionsDto?> DismissItemAsync(
        int projectId, int meetingId, int index, CancellationToken cancellationToken)
    {
        RequireSignedIn();
        await MeetingProjectStatusAsync(projectId, meetingId, cancellationToken);
        var (run, result, item) = await PendingItemAsync(projectId, meetingId, index, cancellationToken);
        item.State = MeetingActionState.Dismissed;
        run.Result = AutomationRules.Write(result);
        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetAsync(projectId, meetingId, cancellationToken);
    }

    public async Task DismissAsync(int projectId, int meetingId, CancellationToken cancellationToken)
    {
        var userId = RequireSignedIn();
        await MeetingProjectStatusAsync(projectId, meetingId, cancellationToken);
        var (run, _) = await ShownRunAsync(projectId, meetingId, cancellationToken);
        run.Resolution = AutomationRunResolution.Dismissed;
        run.ResolvedById = userId;
        run.ResolvedAt = timeProvider.GetUtcNow().UtcDateTime;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<MeetingActionsDto?> RetryAsync(int projectId, int meetingId, CancellationToken cancellationToken)
    {
        RequireSignedIn();
        await MeetingProjectStatusAsync(projectId, meetingId, cancellationToken);
        var (run, _) = await ShownRunAsync(projectId, meetingId, cancellationToken);
        await dbContext.RetryAsync(run, cancellationToken);
        return await GetAsync(projectId, meetingId, cancellationToken);
    }

    // ---- The automation ----

    public async Task<int> QueueAsync(DateTime since, CancellationToken cancellationToken)
    {
        var meetings = await dbContext.Meetings.AsNoTracking()
            .Where(m => m.CreatedAt >= since
                && ProjectStatusRules.OpenStatuses.Contains(m.Project.Status)
                && (m.Summary != null || m.NextSteps != null)
                && !dbContext.OpenIssues.Any(x => x.SourceMeetingId == m.Id)
                && !dbContext.AutomationRuns.Any(r => r.Kind == AutomationKind.MeetingActions && r.MeetingId == m.Id))
            .OrderBy(m => m.Id)
            .Select(m => new { m.Id, m.ProjectId })
            .ToListAsync(cancellationToken);
        if (meetings.Count == 0)
        {
            return 0;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        dbContext.AutomationRuns.AddRange(meetings.Select(m => new AutomationRun
        {
            Kind = AutomationKind.MeetingActions, ProjectId = m.ProjectId, MeetingId = m.Id, CreatedAt = now,
        }));
        await dbContext.SaveChangesAsync(cancellationToken);
        return meetings.Count;
    }

    public async Task ExecuteAsync(AutomationRun run, CancellationToken cancellationToken)
    {
        var meeting = await dbContext.Meetings.AsNoTracking()
            .Include(m => m.Project)
            .SingleAsync(m => m.Id == run.MeetingId, cancellationToken);
        var hasIssues = await dbContext.OpenIssues.AnyAsync(x => x.SourceMeetingId == meeting.Id, cancellationToken);
        if (!ProjectStatusRules.TakesRecords(meeting.Project.Status) || hasIssues)
        {
            // Someone added the open issues, or the project stopped taking records, before the assistant got to it.
            Complete(run, new MeetingActionsResult(), null);
            await dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        var model = await _gate.EnsureCompanyAllowsAsync(sendsText: true, cancellationToken);
        var answer = await _gate.TrackAsync(
            AiAssistant.MeetingActions, meeting.ProjectId, model,
            () => agents.SuggestOpenIssuesAsync(
                new MeetingAgentRequest(
                    meeting.Project.Code,
                    meeting.Date,
                    MeetingActionsRules.NotesOf(meeting.Agenda, meeting.Summary, meeting.NextSteps),
                    null,
                    model),
                cancellationToken),
            r => r.Usage,
            cancellationToken);

        var users = await dbContext.Users.AsNoTracking()
            .Where(u => u.IsActive)
            .Select(u => new ActionOwners.User(u.Id, u.FullName))
            .ToListAsync(cancellationToken);
        var participants = meeting.Participants.Select(p => p.Name).ToList();

        var result = new MeetingActionsResult { Summary = OpenIssueRules.Clean(answer.Summary) };
        foreach (var suggestion in answer.Items)
        {
            if (result.Items.Count >= MeetingActionsRules.MaxItems
                || !Enum.TryParse<OpenIssueType>(suggestion.Type, out var type) || !Enum.IsDefined(type)
                || OpenIssueRules.Clean(suggestion.Title) is not { Length: <= MeetingActionsRules.MaxTitleLength } title)
            {
                continue;
            }

            var item = new MeetingActionItem
            {
                Index = result.Items.Count,
                Type = type,
                Title = title,
                Description = OpenIssueRules.Clean(suggestion.Description) is { } description
                    ? AutomationRules.Cut(description, MeetingActionsRules.MaxDescriptionLength)
                    : null,
                DueDate = type == OpenIssueType.Decision ? null : suggestion.DueDate,
                Evidence = OpenIssueRules.Clean(suggestion.Evidence),
                Warnings = [.. suggestion.Warnings],
            };
            if (type != OpenIssueType.Decision)
            {
                var owner = ActionOwners.Resolve(OpenIssueRules.Clean(suggestion.OwnerName), users, participants);
                item.OwnerUserId = owner.UserId;
                item.OwnerName = owner.Name is { } name ? AutomationRules.Cut(name, MeetingActionsRules.MaxOwnerNameLength) : null;
                if (owner.Warning is { } warning)
                {
                    item.Warnings.Add(warning);
                }
            }

            result.Items.Add(item);
        }

        Complete(run, result, answer.ModelName);
        await dbContext.SaveChangesAsync(cancellationToken);

        if (result.Items.Count > 0)
        {
            await notifications.NotifyFromAssistantAsync(
                [meeting.RecordedById, meeting.CreatedById],
                meeting.ProjectId,
                $"{meeting.Project.Code} · {meeting.Code} tutanağı için asistanın {result.Items.Count} önerisi var.",
                cancellationToken);
        }
    }

    // ---- Helpers ----

    private int RequireSignedIn() =>
        currentUser.UserId ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");

    /// <summary>404 for unknown minutes; the project's status otherwise.</summary>
    private async Task<Domain.Projects.ProjectStatus> MeetingProjectStatusAsync(
        int projectId, int meetingId, CancellationToken cancellationToken) =>
        await dbContext.Meetings.AsNoTracking()
            .Where(m => m.Id == meetingId && m.ProjectId == projectId)
            .Select(m => (Domain.Projects.ProjectStatus?)m.Project.Status)
            .SingleOrDefaultAsync(cancellationToken)
        ?? throw new NotFoundException("Tutanak bulunamadı.");

    private async Task<AutomationRun?> RunOfAsync(
        int projectId, int meetingId, bool tracked, CancellationToken cancellationToken)
    {
        var runs = dbContext.AutomationRuns.Where(r =>
            r.Kind == AutomationKind.MeetingActions && r.ProjectId == projectId && r.MeetingId == meetingId);
        return await (tracked ? runs : runs.AsNoTracking()).SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<(AutomationRun Run, MeetingActionsResult? Result)> ShownRunAsync(
        int projectId, int meetingId, CancellationToken cancellationToken)
    {
        var run = await RunOfAsync(projectId, meetingId, tracked: true, cancellationToken);
        var result = AutomationRules.Read<MeetingActionsResult>(run?.Result);
        return run is not null && MeetingActionsRules.IsShown(run, result)
            ? (run, result)
            : throw new NotFoundException(AutomationRules.NotFoundMessage);
    }

    private async Task<(AutomationRun Run, MeetingActionsResult Result, MeetingActionItem Item)> PendingItemAsync(
        int projectId, int meetingId, int index, CancellationToken cancellationToken)
    {
        var (run, result) = await ShownRunAsync(projectId, meetingId, cancellationToken);
        var item = result?.Items.SingleOrDefault(i => i.Index == index);
        if (result is null || item is null)
        {
            throw new NotFoundException(AutomationRules.NotFoundMessage);
        }

        return item.State == MeetingActionState.Pending
            ? (run, result, item)
            : throw new BusinessRuleException("Bu öneri için zaten karar verildi.");
    }

    private void Complete(AutomationRun run, MeetingActionsResult result, string? modelName)
    {
        run.Result = AutomationRules.Write(result);
        run.ModelName = modelName is null ? null : AutomationRules.Cut(modelName, AutomationRun.MaxModelLength);
        run.LastError = null;
        run.Status = AutomationRunStatus.Done;
        run.CompletedAt = timeProvider.GetUtcNow().UtcDateTime;
    }
}
