using Isdlc.Application.Common.Interfaces;
using Isdlc.Domain.Integrations;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Integrations;

public class AzureDevOpsSyncService(
    IApplicationDbContext dbContext,
    ISecretProtector secrets,
    IAzureDevOpsClient azure,
    TimeProvider? timeProvider = null) : IAzureDevOpsSyncService
{
    /// <summary>Items sent in one run; the rest wait for the next one.</summary>
    public const int BatchSize = 200;

    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    public async Task<AzureDevOpsPushSummary> PushPendingAsync(
        int? projectId, int? workItemId, CancellationToken cancellationToken)
    {
        var connection = await dbContext.AzureDevOpsConnections.SingleOrDefaultAsync(cancellationToken);
        if (connection is null || !connection.IsActive)
        {
            return new AzureDevOpsPushSummary(0, 0, AzureDevOpsSyncRules.NoConnection);
        }

        if (connection.LastError is { } blocked)
        {
            return new AzureDevOpsPushSummary(0, 0, blocked);
        }

        if (secrets.TryUnprotect(connection.EncryptedToken) is not { } token)
        {
            return await BlockAsync(connection, AzureDevOpsRules.TokenUnreadable, 0, 0, cancellationToken);
        }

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
