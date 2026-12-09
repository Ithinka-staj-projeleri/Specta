using Isdlc.Domain.Integrations;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Isdlc.Infrastructure.Integrations;

/// <summary>
/// Marks work items whose synchronized fields changed as "to be sent" to Azure DevOps, whichever service changed them
/// (form, bulk change, template...), so the work item module needs no knowledge of the integration:
///   - a new work item in a project linked to Azure DevOps gets a link (pending);
///   - a change of the title, status or priority, or an added or removed assignee, raises the link's ChangeCount.
/// The description is sent only when the item is opened in Azure. A change pulled from Azure is not marked (it is saved
/// together with the link's new revision). Contract: docs/azure-devops.md → 4, 5.1.
/// Registered first, so TenantInterceptor and AuditableEntityInterceptor fill the links it adds.
/// </summary>
public class AzureDevOpsChangeInterceptor : SaveChangesInterceptor
{
    private static readonly string[] SynchronizedFields =
        [nameof(WorkItem.Title), nameof(WorkItem.Status), nameof(WorkItem.Priority)];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context)
        {
            MarkChangesAsync(context, CancellationToken.None).GetAwaiter().GetResult();
        }

        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context)
        {
            await MarkChangesAsync(context, cancellationToken);
        }

        return result;
    }

    private static async Task MarkChangesAsync(DbContext context, CancellationToken cancellationToken)
    {
        var tracker = context.ChangeTracker;

        var added = tracker.Entries<WorkItem>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity)
            .ToList();

        var changedIds = tracker.Entries<WorkItem>()
            .Where(e => e.State == EntityState.Modified
                        && SynchronizedFields.Any(field => e.Property(field).IsModified))
            .Select(e => e.Entity.Id)
            .Concat(tracker.Entries<WorkItemAssignee>()
                .Where(e => e.State is EntityState.Added or EntityState.Deleted)
                // An assignee of a new item has no real item id yet; the new item's link covers it.
                .Where(e => !e.Property(x => x.WorkItemId).IsTemporary && e.Entity.WorkItemId > 0)
                .Select(e => e.Entity.WorkItemId))
            .Distinct()
            .ToList();

        if (added.Count > 0)
        {
            var projectIds = added.Select(w => w.ProjectId).Distinct().ToList();
            var linked = await context.Set<AzureDevOpsProjectLink>()
                .AsNoTracking()
                .Where(l => l.IsActive && projectIds.Contains(l.ProjectId))
                .Select(l => new { l.ProjectId, l.AzureProjectId })
                .ToDictionaryAsync(l => l.ProjectId, l => l.AzureProjectId, cancellationToken);

            foreach (var item in added.Where(w => linked.ContainsKey(w.ProjectId)))
            {
                context.Add(new AzureDevOpsWorkItemLink
                {
                    WorkItem = item,
                    ProjectId = item.ProjectId,
                    AzureProjectId = linked[item.ProjectId],
                    ChangeCount = 1,
                });
            }
        }

        if (changedIds.Count > 0)
        {
            var links = await context.Set<AzureDevOpsWorkItemLink>()
                .Where(l => changedIds.Contains(l.WorkItemId))
                .ToListAsync(cancellationToken);

            // A save that also writes the link's Azure revision is the pull writing Azure's change into the task
            // (AzureDevOpsSyncService.PullAsync): that change is not sent back to Azure.
            foreach (var link in links.Where(l => !context.Entry(l).Property(x => x.ExternalRevision).IsModified))
            {
                // Only this column is written, so a synchronization saving the same row at the same time loses nothing.
                context.Entry(link).Property(l => l.ChangeCount).CurrentValue = link.ChangeCount + 1;
            }
        }
    }
}
