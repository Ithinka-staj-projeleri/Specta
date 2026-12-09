using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Notifications;
using Isdlc.Application.Projects;
using Isdlc.Application.WorkItems;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Integrations;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Integrations;

public class AzureDevOpsSyncService(
    IApplicationDbContext dbContext,
    ISecretProtector secrets,
    IAzureDevOpsClient azure,
    INotificationService notifications,
    TimeProvider? timeProvider = null) : IAzureDevOpsSyncService
{
    /// <summary>Items sent in one run; the rest wait for the next one.</summary>
    public const int BatchSize = 200;

    /// <summary>Azure reads at most this many items at once.</summary>
    public const int MaxItemsPerRead = 200;

    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    public async Task<AzureDevOpsPushSummary> PushPendingAsync(
        int? projectId, int? workItemId, CancellationToken cancellationToken)
    {
        var (opened, blocked) = await OpenAsync(cancellationToken);
        if (opened is null)
        {
            return new AzureDevOpsPushSummary(0, 0, blocked);
        }

        var (connection, token) = opened;

        var pending = await (
                from link in dbContext.AzureDevOpsWorkItemLinks
                join projectLink in dbContext.AzureDevOpsProjectLinks on link.ProjectId equals projectLink.ProjectId
                where projectLink.IsActive
                      && projectLink.AzureProjectId == link.AzureProjectId
                      && !link.IsFailed
                      && link.ChangeCount > link.PushedChangeCount
                      && (projectId == null || link.ProjectId == projectId)
                      && (workItemId == null || link.WorkItemId == workItemId)
                orderby link.Id
                select link)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);
        if (pending.Count == 0)
        {
            return new AzureDevOpsPushSummary(0, 0);
        }

        var projectIds = pending.Select(l => l.ProjectId).Distinct().ToList();
        var projectLinks = await dbContext.AzureDevOpsProjectLinks
            .AsNoTracking()
            .Where(p => p.IsActive && projectIds.Contains(p.ProjectId))
            .ToDictionaryAsync(p => p.ProjectId, cancellationToken);

        var types = new Dictionary<(Guid, string), AzureDevOpsWorkItemType?>();
        int pushed = 0, failed = 0;

        foreach (var link in pending)
        {
            var projectLink = projectLinks[link.ProjectId];

            var key = (projectLink.AzureProjectId, projectLink.WorkItemType.ToLowerInvariant());
            if (!types.TryGetValue(key, out var type))
            {
                var listed = await azure.ListWorkItemTypesAsync(
                    connection.OrganizationUrl, token, projectLink.AzureProjectId, cancellationToken);
                switch (listed.Outcome)
                {
                    case AzureDevOpsOutcome.Ok:
                        type = listed.Value!.FirstOrDefault(t =>
                            string.Equals(t.Name, projectLink.WorkItemType, StringComparison.OrdinalIgnoreCase));
                        types[key] = type;
                        break;
                    case AzureDevOpsOutcome.Unauthorized:
                        return await BlockAsync(connection, AzureDevOpsSyncRules.TokenExpired, pushed, failed, cancellationToken);
                    case AzureDevOpsOutcome.NotFound:
                        type = null;
                        types[key] = null;
                        break;
                    default:
                        // Azure is not answering: try again in the next run.
                        return new AzureDevOpsPushSummary(pushed, failed);
                }
            }

            if (type is null)
            {
                failed++;
                await GiveUpAsync(link, AzureDevOpsSyncRules.WorkItemTypeNotFound, cancellationToken);
                continue;
            }

            var item = await dbContext.WorkItems
                .AsNoTracking()
                .Where(w => w.Id == link.WorkItemId)
                .Select(w => new
                {
                    w.Title,
                    w.Description,
                    w.Status,
                    w.Priority,
                    Assignee = w.Assignees.OrderBy(a => a.Id).Select(a => a.User.Email).FirstOrDefault(),
                })
                .SingleAsync(cancellationToken);

            if (AzureDevOpsSyncRules.ToState(item.Status, type.States) is not { } state)
            {
                failed++;
                await GiveUpAsync(link, AzureDevOpsSyncRules.NoUsableState, cancellationToken);
                continue;
            }

            var seen = link.ChangeCount;
            var fields = new AzureDevOpsWorkItemFields(
                item.Title,
                state,
                type.HasPriority ? AzureDevOpsSyncRules.ToPriority(item.Priority) : null,
                item.Assignee,
                AzureDevOpsSyncRules.ToHtml(item.Description),
                projectLink.AreaPath,
                AzureDevOpsSyncRules.Tag);

            var result = await WriteAsync(connection.OrganizationUrl, token, projectLink, link, fields, cancellationToken);
            // The person may not be in the Azure organization: send the item without an assignee rather than not at all.
            if (result.Outcome == AzureDevOpsOutcome.Rejected && fields.AssignedTo is not null)
            {
                result = await WriteAsync(
                    connection.OrganizationUrl, token, projectLink, link, fields with { AssignedTo = null }, cancellationToken);
            }

            var now = _time.GetUtcNow().UtcDateTime;
            switch (result.Outcome)
            {
                case AzureDevOpsOutcome.Ok:
                    var written = result.Value!;
                    link.ExternalId = written.Id;
                    link.ExternalUrl = written.Url
                                       ?? link.ExternalUrl
                                       ?? $"{connection.OrganizationUrl}/{projectLink.AzureProjectId}/_workitems/edit/{written.Id}";
                    link.ExternalRevision = written.Revision;
                    link.ExternalState = written.State ?? state;
                    link.PushedChangeCount = seen;
                    link.Attempts = 0;
                    link.LastError = null;
                    link.LastSyncedAt = now;
                    connection.LastCheckedAt = now;
                    pushed++;
                    break;

                case AzureDevOpsOutcome.Unauthorized:
                    return await BlockAsync(connection, AzureDevOpsSyncRules.TokenExpired, pushed, failed, cancellationToken);

                case AzureDevOpsOutcome.NotFound:
                    // The item was deleted in Azure: sending it again opens a new one.
                    link.ExternalId = null;
                    link.ExternalUrl = null;
                    link.ExternalRevision = null;
                    link.ExternalState = null;
                    link.IsFailed = true;
                    link.LastError = AzureDevOpsSyncRules.ItemNotFound;
                    failed++;
                    break;

                case AzureDevOpsOutcome.Rejected:
                    link.IsFailed = true;
                    link.LastError = AzureDevOpsSyncRules.Rejected(result.Message);
                    failed++;
                    break;

                default:
                    link.Attempts++;
                    link.LastError = AzureDevOpsRules.Unavailable;
                    if (link.Attempts >= AzureDevOpsWorkItemLink.MaxAttempts)
                    {
                        link.IsFailed = true;
                        failed++;
                    }

                    break;
            }

            // One save per item: a number Azure gave is never lost, so an item is never opened twice.
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new AzureDevOpsPushSummary(pushed, failed);
    }

    public async Task<AzureDevOpsPullSummary> PullAsync(int? projectId, CancellationToken cancellationToken)
    {
        var (opened, blocked) = await OpenAsync(cancellationToken);
        if (opened is null)
        {
            return new AzureDevOpsPullSummary(0, blocked);
        }

        var (connection, token) = opened;
        var organizationUrl = connection.OrganizationUrl;
        var startedAt = _time.GetUtcNow().UtcDateTime;
        var projectLinks = await dbContext.AzureDevOpsProjectLinks
            .AsNoTracking()
            .Where(p => p.IsActive && (projectId == null || p.ProjectId == projectId))
            .OrderBy(p => p.ProjectId)
            .Select(p => new PulledProject(p.ProjectId, p.AzureProjectId, p.CreatedAt, p.Project.Status))
            .ToListAsync(cancellationToken);

        var pulled = 0;
        // A project that takes no records gets nothing from Azure (4.2).
        foreach (var project in projectLinks.Where(p => ProjectStatusRules.TakesRecords(p.Status)))
        {
            var since = (connection.LastPulledAt ?? project.LinkedAt).AddMinutes(-1);
            var changed = await azure.QueryChangedWorkItemsAsync(
                organizationUrl, token, project.AzureProjectId, since, cancellationToken);
            if (await StopsTheRunAsync(changed.Outcome, connection, cancellationToken) is { } stop)
            {
                return new AzureDevOpsPullSummary(pulled, stop.Blocked);
            }

            if (changed.Outcome != AzureDevOpsOutcome.Ok)
            {
                // The Azure project is gone or refused the query: sending shows it on the project's items.
                continue;
            }

            IReadOnlyList<AzureDevOpsWorkItemType>? types = null;
            foreach (var numbers in changed.Value!.Chunk(MaxItemsPerRead))
            {
                var links = await dbContext.AzureDevOpsWorkItemLinks
                    .Where(l => l.ProjectId == project.ProjectId
                                && l.AzureProjectId == project.AzureProjectId
                                && l.ExternalId != null
                                && numbers.Contains(l.ExternalId.Value))
                    .ToListAsync(cancellationToken);
                if (links.Count == 0)
                {
                    continue;
                }

                if (types is null)
                {
                    var listed = await azure.ListWorkItemTypesAsync(
                        organizationUrl, token, project.AzureProjectId, cancellationToken);
                    if (await StopsTheRunAsync(listed.Outcome, connection, cancellationToken) is { } typesStop)
                    {
                        return new AzureDevOpsPullSummary(pulled, typesStop.Blocked);
                    }

                    types = listed.Value ?? [];
                }

                var read = await azure.GetWorkItemsAsync(
                    organizationUrl, token, links.Select(l => l.ExternalId!.Value).ToList(), cancellationToken);
                if (await StopsTheRunAsync(read.Outcome, connection, cancellationToken) is { } readStop)
                {
                    return new AzureDevOpsPullSummary(pulled, readStop.Blocked);
                }

                foreach (var azureItem in read.Value ?? [])
                {
                    var link = links.Single(l => l.ExternalId == azureItem.Id);
                    if (await ApplyAsync(link, azureItem, types, cancellationToken))
                    {
                        pulled++;
                    }
                }
            }
        }

        // Only a run over every project moves the starting point; a run for one project would skip the others' changes.
        if (projectId is null)
        {
            connection.LastPulledAt = startedAt;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return new AzureDevOpsPullSummary(pulled);
    }

    private sealed record PulledProject(int ProjectId, Guid AzureProjectId, DateTime LinkedAt, Domain.Projects.ProjectStatus Status);

    private sealed record Stop(string? Blocked);

    /// <summary>
    /// A refused token stops the company's synchronization; no answer stops this run (the starting point stays, so the next
    /// run reads the same changes). Null: go on.
    /// </summary>
    private async Task<Stop?> StopsTheRunAsync(
        AzureDevOpsOutcome outcome, AzureDevOpsConnection connection, CancellationToken cancellationToken)
    {
        switch (outcome)
        {
            case AzureDevOpsOutcome.Unauthorized:
                connection.LastError = AzureDevOpsSyncRules.TokenExpired;
                await dbContext.SaveChangesAsync(cancellationToken);
                return new Stop(AzureDevOpsSyncRules.TokenExpired);
            case AzureDevOpsOutcome.Unavailable:
                return new Stop(null);
            default:
                return null;
        }
    }

    /// <summary>
    /// Writes one Azure item into its task (docs/azure-devops.md → 4): title, priority, an assignee added, and the status
    /// when Specta's rules allow it. A revision already seen is skipped. When the task also changed and is not sent yet, the
    /// later change wins: Specta's is sent next and overwrites Azure's. Writing the link's revision in the same save tells
    /// AzureDevOpsChangeInterceptor the change came from Azure, so it is not sent back.
    /// </summary>
    private async Task<bool> ApplyAsync(
        AzureDevOpsWorkItemLink link,
        AzureDevOpsWorkItemSnapshot azureItem,
        IReadOnlyList<AzureDevOpsWorkItemType> types,
        CancellationToken cancellationToken)
    {
        if (azureItem.Revision <= (link.ExternalRevision ?? 0))
        {
            return false;
        }

        var item = await dbContext.WorkItems
            .Include(w => w.Assignees)
            .SingleAsync(w => w.Id == link.WorkItemId, cancellationToken);

        var spectaPending = link.ChangeCount > link.PushedChangeCount;
        if (spectaPending && !AzureDevOpsSyncRules.AzureWins(item.UpdatedAt ?? item.CreatedAt, azureItem.ChangedDate))
        {
            return false;
        }

        var previousStatus = item.Status;
        string? note = null;

        var title = AzureDevOpsSyncRules.Truncate(azureItem.Title.Trim(), AzureDevOpsSyncRules.TitleMaxLength);
        if (title.Length > 0)
        {
            item.Title = title;
        }

        var type = types.FirstOrDefault(t =>
            string.Equals(t.Name, azureItem.WorkItemType, StringComparison.OrdinalIgnoreCase));
        if (type is { HasPriority: true })
        {
            item.Priority = AzureDevOpsSyncRules.FromPriority(azureItem.Priority);
        }

        if (type is not null
            && AzureDevOpsSyncRules.CategoryOf(azureItem.State, type.States) is { } category
            && AzureDevOpsSyncRules.FromCategory(item.Status, category, type.States.Select(s => s.Category).ToHashSet())
                is { } target
            && target != item.Status)
        {
            note = await WhyStatusNotAppliedAsync(item, target, cancellationToken);
            if (note is null)
            {
                var timestamps = WorkItemRules.TimestampsAfter(
                    target, new WorkItemTimestamps(item.CompletedAt, item.CanceledAt), _time.GetUtcNow().UtcDateTime);
                item.Status = target;
                item.CompletedAt = timestamps.CompletedAt;
                item.CanceledAt = timestamps.CanceledAt;
            }
        }

        // Azure has one assignee: a company user is added; nobody is removed (4).
        int? addedAssignee = null;
        if (!string.IsNullOrWhiteSpace(azureItem.AssignedTo))
        {
            var email = azureItem.AssignedTo.Trim();
            var userId = await dbContext.Users
                .Where(u => u.IsActive && u.Email == email)
                .Select(u => (int?)u.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (userId is { } id && item.Assignees.All(a => a.UserId != id))
            {
                item.Assignees.Add(new WorkItemAssignee { ProjectId = item.ProjectId, UserId = id });
                addedAssignee = id;
            }
        }

        link.ExternalRevision = azureItem.Revision;
        link.ExternalState = AzureDevOpsSyncRules.Truncate(azureItem.State, AzureDevOpsWorkItemLink.ExternalStateMaxLength);
        link.LastSyncedAt = _time.GetUtcNow().UtcDateTime;
        if (!link.IsFailed)
        {
            link.LastError = note;
        }

        if (spectaPending)
        {
            // Azure's change was later: Specta's unsent change is replaced, not sent over it.
            link.PushedChangeCount = link.ChangeCount;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        await NotifyAsync(item, previousStatus, addedAssignee, cancellationToken);
        return true;
    }

    /// <summary>The rules a status change from the screen goes through (4.2); null when the change is allowed.</summary>
    private async Task<string?> WhyStatusNotAppliedAsync(WorkItem item, WorkItemStatus target, CancellationToken cancellationToken)
    {
        if (target == WorkItemStatus.Done && item.RequiresApproval)
        {
            return AzureDevOpsSyncRules.ApprovalRequired;
        }

        var awaited = await dbContext.WorkItemDependencies
            .AsNoTracking()
            .Where(d => d.WorkItemId == item.Id)
            .Select(d => new WorkItemRef(d.WaitsFor.Id, d.WaitsFor.ProjectId, d.WaitsFor.Code, d.WaitsFor.Title, d.WaitsFor.Status))
            .ToListAsync(cancellationToken);

        return WorkItemRules.WhyWaiting(item.Status, target, awaited) is { } reason
            ? AzureDevOpsSyncRules.StatusNotApplied(reason)
            : null;
    }

    /// <summary>The notifications a change from the screen sends (docs/work-items.md → 7).</summary>
    private async Task NotifyAsync(
        WorkItem item, WorkItemStatus previousStatus, int? addedAssignee, CancellationToken cancellationToken)
    {
        if (addedAssignee is { } userId)
        {
            await notifications.NotifyUsersAsync(
                [userId], item.ProjectId, $"{item.Code} {item.Title} görevine sorumlu olarak eklendiniz.", cancellationToken);
        }

        if (item.RequiresApproval && item.Status == WorkItemStatus.InReview && previousStatus != WorkItemStatus.InReview)
        {
            await notifications.NotifyPermissionAsync(
                Permission.Approval, item.ProjectId, $"{item.Code} {item.Title} görevi onayınızı bekliyor.", cancellationToken);
        }

        if (!WorkItemRules.JustFinished(previousStatus, item.Status))
        {
            return;
        }

        var waiting = await dbContext.WorkItems
            .AsNoTracking()
            .Where(x => (x.Status == WorkItemStatus.Backlog || x.Status == WorkItemStatus.Todo)
                        && x.WaitsFor.Any(d => d.WaitsForId == item.Id))
            .Select(x => new
            {
                x.Code,
                x.Title,
                AwaitedStatuses = x.WaitsFor.Select(d => d.WaitsFor.Status).ToList(),
                AssigneeIds = x.Assignees.Select(a => a.UserId).ToList(),
            })
            .ToListAsync(cancellationToken);

        foreach (var w in waiting.Where(w => w.AssigneeIds.Count > 0 && WorkItemRules.CanStartNow(w.AwaitedStatuses)))
        {
            await notifications.NotifyUsersAsync(
                w.AssigneeIds, item.ProjectId, $"{w.Code} {w.Title} görevi artık başlayabilir.", cancellationToken);
        }
    }

    private sealed record Opened(AzureDevOpsConnection Connection, string Token);

    /// <summary>The company's connection and token, or why nothing can be synchronized now.</summary>
    private async Task<(Opened? Opened, string? Blocked)> OpenAsync(
        CancellationToken cancellationToken)
    {
        var connection = await dbContext.AzureDevOpsConnections.SingleOrDefaultAsync(cancellationToken);
        if (connection is null || !connection.IsActive)
        {
            return (null, AzureDevOpsSyncRules.NoConnection);
        }

        if (connection.LastError is { } blocked)
        {
            return (null, blocked);
        }

        if (secrets.TryUnprotect(connection.EncryptedToken) is not { } token)
        {
            connection.LastError = AzureDevOpsRules.TokenUnreadable;
            await dbContext.SaveChangesAsync(cancellationToken);
            return (null, AzureDevOpsRules.TokenUnreadable);
        }

        return (new Opened(connection, token), null);
    }

    private Task<AzureDevOpsResult<AzureDevOpsWorkItem>> WriteAsync(
        string organizationUrl,
        string token,
        AzureDevOpsProjectLink projectLink,
        AzureDevOpsWorkItemLink link,
        AzureDevOpsWorkItemFields fields,
        CancellationToken cancellationToken) =>
        link.ExternalId is { } externalId
            ? azure.UpdateWorkItemAsync(organizationUrl, token, externalId, fields, cancellationToken)
            : azure.CreateWorkItemAsync(
                organizationUrl, token, projectLink.AzureProjectId, projectLink.WorkItemType, fields, cancellationToken);

    private async Task GiveUpAsync(AzureDevOpsWorkItemLink link, string reason, CancellationToken cancellationToken)
    {
        link.IsFailed = true;
        link.LastError = reason;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Stops the company's synchronization until the connection is saved again (which clears LastError).</summary>
    private async Task<AzureDevOpsPushSummary> BlockAsync(
        AzureDevOpsConnection connection, string reason, int pushed, int failed, CancellationToken cancellationToken)
    {
        connection.LastError = reason;
        await dbContext.SaveChangesAsync(cancellationToken);
        return new AzureDevOpsPushSummary(pushed, failed, reason);
    }
}
