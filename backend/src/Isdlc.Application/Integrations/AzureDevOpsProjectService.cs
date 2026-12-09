using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;
using Isdlc.Application.Integrations.Dtos;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Integrations;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Integrations;

public class AzureDevOpsProjectService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    ISecretProtector secrets,
    IAzureDevOpsClient azure,
    IAzureDevOpsSyncService sync) : IAzureDevOpsProjectService
{
    public async Task<IReadOnlyList<AzureDevOpsProject>> ListAzureProjectsAsync(CancellationToken cancellationToken)
    {
        await EnsureCanLinkAsync(cancellationToken);
        var (url, token) = await RequireConnectionAsync(cancellationToken);
        return Unwrap(await azure.ListProjectsAsync(url, token, cancellationToken), "azureProjectId");
    }

    public async Task<IReadOnlyList<AzureDevOpsWorkItemType>> ListWorkItemTypesAsync(
        Guid azureProjectId, CancellationToken cancellationToken)
    {
        await EnsureCanLinkAsync(cancellationToken);
        var (url, token) = await RequireConnectionAsync(cancellationToken);
        return Unwrap(await azure.ListWorkItemTypesAsync(url, token, azureProjectId, cancellationToken), "azureProjectId");
    }

    public async Task<AzureDevOpsProjectLinkDto> GetLinkAsync(int projectId, CancellationToken cancellationToken)
    {
        await EnsureSignedInAsync(cancellationToken);
        await dbContext.GetProjectAsync(projectId, cancellationToken);

        var connection = await dbContext.AzureDevOpsConnections
            .AsNoTracking()
            .Select(c => new { c.IsActive, c.LastError })
            .SingleOrDefaultAsync(cancellationToken);
        var available = connection is { IsActive: true };

        var link = await dbContext.AzureDevOpsProjectLinks
            .AsNoTracking()
            .SingleOrDefaultAsync(l => l.ProjectId == projectId && l.IsActive, cancellationToken);
        if (link is null)
        {
            return new AzureDevOpsProjectLinkDto(
                available, false, null, null, null, null, 0, 0, 0, available ? connection!.LastError : null);
        }

        var statuses = (await LinkRowsAsync(projectId, cancellationToken))
            .Select(r => AzureDevOpsSyncRules.StatusOf(r.AzureProjectId, r.IsFailed, r.ChangeCount, r.PushedChangeCount, link.AzureProjectId))
            .ToList();

        return new AzureDevOpsProjectLinkDto(
            available,
            true,
            link.AzureProjectId,
            link.AzureProjectName,
            link.WorkItemType,
            link.AreaPath,
            statuses.Count(s => s == AzureDevOpsSyncStatus.Pending),
            statuses.Count(s => s == AzureDevOpsSyncStatus.Synced),
            statuses.Count(s => s == AzureDevOpsSyncStatus.Failed),
            available ? connection!.LastError : null);
    }

    public async Task<AzureDevOpsProjectLinkDto> SaveLinkAsync(
        int projectId, SaveAzureDevOpsProjectLinkDto request, CancellationToken cancellationToken)
    {
        await EnsureCanLinkAsync(cancellationToken);
        await dbContext.GetWritableProjectAsync(projectId, cancellationToken);
        var (url, token) = await RequireConnectionAsync(cancellationToken);

        var azureProjectId = request.AzureProjectId!.Value;
        var link = await dbContext.AzureDevOpsProjectLinks.SingleOrDefaultAsync(l => l.ProjectId == projectId, cancellationToken);
        if (link is { IsActive: true } && link.AzureProjectId != azureProjectId)
        {
            throw new BusinessRuleException(AzureDevOpsSyncRules.ChangeLinkFirst);
        }

        var azureProject = Unwrap(await azure.ListProjectsAsync(url, token, cancellationToken), "azureProjectId")
            .FirstOrDefault(p => p.Id == azureProjectId)
            ?? throw FieldError("azureProjectId", AzureDevOpsSyncRules.AzureProjectNotFound);

        var type = Unwrap(await azure.ListWorkItemTypesAsync(url, token, azureProjectId, cancellationToken), "azureProjectId")
            .FirstOrDefault(t => string.Equals(t.Name, request.WorkItemType?.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw FieldError("workItemType", AzureDevOpsSyncRules.WorkItemTypeNotFound);

        if (link is null)
        {
            link = new AzureDevOpsProjectLink { ProjectId = projectId };
            dbContext.AzureDevOpsProjectLinks.Add(link);
        }

        link.AzureProjectId = azureProject.Id;
        link.AzureProjectName = AzureDevOpsSyncRules.Truncate(azureProject.Name, AzureDevOpsProjectLink.AzureProjectNameMaxLength);
        link.WorkItemType = type.Name;
        link.AreaPath = string.IsNullOrWhiteSpace(request.AreaPath) ? null : request.AreaPath.Trim();
        link.IsActive = true;

        if (request.SendExistingItems)
        {
            await MarkExistingItemsAsync(projectId, azureProject.Id, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return await GetLinkAsync(projectId, cancellationToken);
    }

    public async Task RemoveLinkAsync(int projectId, CancellationToken cancellationToken)
    {
        await EnsureCanLinkAsync(cancellationToken);
        await dbContext.GetProjectAsync(projectId, cancellationToken);

        var link = await dbContext.AzureDevOpsProjectLinks
            .SingleOrDefaultAsync(l => l.ProjectId == projectId && l.IsActive, cancellationToken)
            ?? throw new BusinessRuleException(AzureDevOpsSyncRules.NotLinked);

        link.IsActive = false;
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AzureDevOpsWorkItemLinkDto>> ListWorkItemLinksAsync(
        int projectId, CancellationToken cancellationToken)
    {
        await EnsureSignedInAsync(cancellationToken);
        await dbContext.GetProjectAsync(projectId, cancellationToken);
        var linkedTo = await LinkedAzureProjectAsync(projectId, cancellationToken);

        return (await LinkRowsAsync(projectId, cancellationToken))
            .Select(r => ToDto(r, linkedTo))
            .ToList();
    }

    public async Task<AzureDevOpsSyncResultDto> SyncAsync(int projectId, CancellationToken cancellationToken)
    {
        await EnsureSignedInAsync(cancellationToken);
        await dbContext.GetProjectAsync(projectId, cancellationToken);
        if (await LinkedAzureProjectAsync(projectId, cancellationToken) is null)
        {
            throw new BusinessRuleException(AzureDevOpsSyncRules.NotLinked);
        }

        var pull = await sync.PullAsync(projectId, cancellationToken);
        var push = await sync.PushPendingAsync(projectId, null, cancellationToken);
        if (push is { Blocked: { } reason, Pushed: 0 } && pull.Pulled == 0)
        {
            throw new BusinessRuleException(reason);
        }

        return new AzureDevOpsSyncResultDto(push.Pushed, pull.Pulled, push.Failed);
    }

    public async Task<AzureDevOpsWorkItemLinkDto> SendWorkItemAsync(
        int projectId, int workItemId, CancellationToken cancellationToken)
    {
        await EnsureSignedInAsync(cancellationToken);
        await dbContext.GetProjectAsync(projectId, cancellationToken);
        var linkedTo = await LinkedAzureProjectAsync(projectId, cancellationToken)
            ?? throw new BusinessRuleException(AzureDevOpsSyncRules.NotLinked);

        if (!await dbContext.WorkItems.AnyAsync(w => w.Id == workItemId && w.ProjectId == projectId, cancellationToken))
        {
            throw new NotFoundException("Görev bulunamadı.");
        }

        var link = await dbContext.AzureDevOpsWorkItemLinks.SingleOrDefaultAsync(l => l.WorkItemId == workItemId, cancellationToken);
        if (link is null)
        {
            dbContext.AzureDevOpsWorkItemLinks.Add(new AzureDevOpsWorkItemLink
            {
                WorkItemId = workItemId, ProjectId = projectId, AzureProjectId = linkedTo, ChangeCount = 1,
            });
        }
        else
        {
            Repoint(link, linkedTo);
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var summary = await sync.PushPendingAsync(projectId, workItemId, cancellationToken);
        if (summary is { Blocked: { } reason, Pushed: 0 })
        {
            throw new BusinessRuleException(reason);
        }

        var row = (await LinkRowsAsync(projectId, cancellationToken)).Single(r => r.WorkItemId == workItemId);
        return ToDto(row, linkedTo);
    }

    /// <summary>The project's items that are not canceled and not linked to this Azure project yet become pending.</summary>
    private async Task MarkExistingItemsAsync(int projectId, Guid azureProjectId, CancellationToken cancellationToken)
    {
        var itemIds = await dbContext.WorkItems
            .Where(w => w.ProjectId == projectId
                        && w.Status != WorkItemStatus.Canceled
                        && w.Status != WorkItemStatus.Duplicate)
            .Select(w => w.Id)
            .ToListAsync(cancellationToken);

        var links = await dbContext.AzureDevOpsWorkItemLinks
            .Where(l => l.ProjectId == projectId)
            .ToDictionaryAsync(l => l.WorkItemId, cancellationToken);

        foreach (var itemId in itemIds)
        {
            if (!links.TryGetValue(itemId, out var link))
            {
                dbContext.AzureDevOpsWorkItemLinks.Add(new AzureDevOpsWorkItemLink
                {
                    WorkItemId = itemId, ProjectId = projectId, AzureProjectId = azureProjectId, ChangeCount = 1,
                });
            }
            else if (link.AzureProjectId != azureProjectId)
            {
                Repoint(link, azureProjectId);
            }
        }
    }

    /// <summary>
    /// Makes the link pending again for the given Azure project: a failed one is tried again, one of another Azure project
    /// starts over there (its old item stays in the old project).
    /// </summary>
    private static void Repoint(AzureDevOpsWorkItemLink link, Guid azureProjectId)
    {
        if (link.AzureProjectId != azureProjectId)
        {
            link.AzureProjectId = azureProjectId;
            link.ExternalId = null;
            link.ExternalUrl = null;
            link.ExternalRevision = null;
            link.ExternalState = null;
            link.LastSyncedAt = null;
        }

        link.IsFailed = false;
        link.Attempts = 0;
        link.LastError = null;
        link.ChangeCount = Math.Max(link.ChangeCount, link.PushedChangeCount) + 1;
    }

    private sealed record LinkRow(
        int WorkItemId, Guid AzureProjectId, int? ExternalId, string? ExternalUrl, string? ExternalState, bool IsFailed,
        int ChangeCount, int PushedChangeCount, DateTime? LastSyncedAt, string? LastError);

    private async Task<List<LinkRow>> LinkRowsAsync(int projectId, CancellationToken cancellationToken) =>
        await dbContext.AzureDevOpsWorkItemLinks
            .AsNoTracking()
            .Where(l => l.ProjectId == projectId)
            .OrderBy(l => l.WorkItemId)
            .Select(l => new LinkRow(
                l.WorkItemId, l.AzureProjectId, l.ExternalId, l.ExternalUrl, l.ExternalState, l.IsFailed,
                l.ChangeCount, l.PushedChangeCount, l.LastSyncedAt, l.LastError))
            .ToListAsync(cancellationToken);

    private static AzureDevOpsWorkItemLinkDto ToDto(LinkRow row, Guid? linkedTo) =>
        new(
            row.WorkItemId,
            row.ExternalId,
            row.ExternalUrl,
            row.ExternalState,
            AzureDevOpsSyncRules.StatusOf(row.AzureProjectId, row.IsFailed, row.ChangeCount, row.PushedChangeCount, linkedTo),
            row.LastSyncedAt,
            row.LastError);

    private async Task<Guid?> LinkedAzureProjectAsync(int projectId, CancellationToken cancellationToken) =>
        await dbContext.AzureDevOpsProjectLinks
            .AsNoTracking()
            .Where(l => l.ProjectId == projectId && l.IsActive)
            .Select(l => (Guid?)l.AzureProjectId)
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>The company's address and readable token; 400 when there is no usable connection.</summary>
    private async Task<(string Url, string Token)> RequireConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = await dbContext.AzureDevOpsConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (connection is not { IsActive: true })
        {
            throw new BusinessRuleException(AzureDevOpsSyncRules.NoConnection);
        }

        if (connection.LastError is { } blocked)
        {
            throw new BusinessRuleException(blocked);
        }

        var token = secrets.TryUnprotect(connection.EncryptedToken)
            ?? throw new BusinessRuleException(AzureDevOpsRules.TokenUnreadable);
        return (connection.OrganizationUrl, token);
    }

    /// <summary>The value, or the exception the screen shows for Azure's answer.</summary>
    private static T Unwrap<T>(AzureDevOpsResult<T> result, string notFoundField) => result.Outcome switch
    {
        AzureDevOpsOutcome.Ok => result.Value!,
        AzureDevOpsOutcome.Unauthorized => throw new BusinessRuleException(AzureDevOpsSyncRules.TokenExpired),
        AzureDevOpsOutcome.NotFound => throw FieldError(notFoundField, AzureDevOpsSyncRules.AzureProjectNotFound),
        AzureDevOpsOutcome.Rejected => throw new BusinessRuleException(AzureDevOpsSyncRules.Rejected(result.Message)),
        _ => throw new ServiceUnavailableException(AzureDevOpsRules.Unavailable),
    };

    private static FieldValidationException FieldError(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });

    private async Task EnsureSignedInAsync(CancellationToken cancellationToken)
    {
        _ = await dbContext.LoadAccessAsync(currentUser.UserId, cancellationToken)
            ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");
    }

    private async Task EnsureCanLinkAsync(CancellationToken cancellationToken)
    {
        var user = await dbContext.LoadAccessAsync(currentUser.UserId, cancellationToken)
            ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");

        if (!user.Has(Permission.ProjectManagement))
        {
            throw new ForbiddenException(PermissionMessages.ForAzureDevOpsLink(user.TenantAdmins));
        }
    }
}
