using System.Linq.Expressions;
using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.Identity;
using Isdlc.Application.Notifications;
using Isdlc.Application.OpenIssues;
using Isdlc.Application.Projects;
using Isdlc.Application.WorkItems.Dtos;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Requirements;
using Isdlc.Domain.WorkItems;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.WorkItems;

public class WorkItemService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    INotificationService notifications,
    TimeProvider timeProvider) : IWorkItemService
{
    public const int MaxBulkCount = 100;

    private const string InactiveMilestone = "Pasif aşamaya görev eklenemez.";
    private const string NotAnActiveUser = "Seçilen kişi şirketin aktif bir kullanıcısı değil.";
    private const string InactiveLabel = "Pasif etiket göreve verilemez.";

    private static readonly WorkItemStatus[] Finished =
        [WorkItemStatus.Done, WorkItemStatus.Canceled, WorkItemStatus.Duplicate];

    private static readonly WorkItemStatus[] NotStarted = [WorkItemStatus.Backlog, WorkItemStatus.Todo];

    public async Task<PagedResult<WorkItemListItemDto>> ListAsync(
        int projectId, WorkItemFilter filter, PageRequest pageRequest, CancellationToken cancellationToken)
    {
        await dbContext.GetProjectAsync(projectId, cancellationToken);

        var query = dbContext.WorkItems.AsNoTracking().Where(x => x.ProjectId == projectId);

        if (filter.Status is { Length: > 0 } statuses)
        {
            query = query.Where(x => statuses.Contains(x.Status));
        }

        if (filter.MilestoneId is { } milestoneId)
        {
            query = milestoneId == 0
                ? query.Where(x => x.MilestoneId == null)
                : query.Where(x => x.MilestoneId == milestoneId);
        }

        if (filter.LabelId is { } labelId)
        {
            query = query.Where(x => x.Labels.Any(l => l.LabelId == labelId));
        }

        if (filter.AssigneeId is { } assigneeId)
        {
            query = query.Where(x => x.Assignees.Any(a => a.UserId == assigneeId));
        }

        if (filter.RequirementId is { } requirementId)
        {
            query = requirementId == 0
                ? query.Where(x => x.RequirementId == null)
                : query.Where(x => x.RequirementId == requirementId);
        }

        if (OpenIssueRules.Clean(filter.Q) is { } text)
        {
            query = query.Where(x => x.Code.Contains(text) || x.Title.Contains(text));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            // Active milestones in their order, then inactive ones, then the items without a milestone.
            .OrderBy(x => x.Milestone == null ? 2 : x.Milestone.IsActive ? 0 : 1)
            .ThenBy(x => x.Milestone == null ? 0 : x.Milestone.SortOrder)
            .ThenBy(x => x.SortOrder)
            .ThenBy(x => x.Id)
            .ApplyPaging(pageRequest)
            .Select(x => new WorkItemListItemDto(
                x.Id,
                x.Code,
                x.Title,
                x.Status,
                x.Priority,
                x.DueDate,
                x.MilestoneId,
                x.SortOrder,
                x.RequiresApproval,
                x.WaitsFor.Any(d => !Finished.Contains(d.WaitsFor.Status)),
                x.Assignees
                    .OrderBy(a => a.User.FullName)
                    .Select(a => new UserSummaryDto(a.User.Id, a.User.FullName))
                    .ToList(),
                x.Labels
                    .OrderBy(l => l.Label.Name)
                    .Select(l => new LabelSummaryDto(l.Label.Id, l.Label.Name, l.Label.Color))
                    .ToList(),
                x.Attachments.Count(a => a.RemovedAt == null),
                x.Requirement == null ? null : new WorkItemRequirementDto(x.Requirement.Id, x.Requirement.Code, x.Requirement.Title)))
            .ToListAsync(cancellationToken);

        return new PagedResult<WorkItemListItemDto>(items, totalCount);
    }

    public async Task<PagedResult<MyWorkItemDto>> ListMineAsync(
        MyWorkItemFilter filter, PageRequest pageRequest, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");
        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

        var query = dbContext.WorkItems.AsNoTracking().Where(x => x.Assignees.Any(a => a.UserId == userId));

        if (!filter.IncludeFinished)
        {
            query = query.Where(x => !Finished.Contains(x.Status) && ProjectStatusRules.OpenStatuses.Contains(x.Project.Status));
        }

        if (filter.Status is { Length: > 0 } statuses)
        {
            query = query.Where(x => statuses.Contains(x.Status));
        }

        if (filter.Overdue)
        {
            query = query.Where(x => x.DueDate != null && x.DueDate < today && !Finished.Contains(x.Status));
        }

        if (OpenIssueRules.Clean(filter.Q) is { } text)
        {
            query = query.Where(x => x.Code.Contains(text) || x.Title.Contains(text)
                || x.Project.Code.Contains(text) || x.Project.Name.Contains(text));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(x => Finished.Contains(x.Status) ? 1 : 0)
            .ThenBy(x => x.DueDate != null && x.DueDate < today ? 0 : 1)
            .ThenBy(x => x.DueDate == null ? 1 : 0)
            .ThenBy(x => x.DueDate)
            // Proje No is a plain number kept as text: shorter first, so 9 comes before 14.
            .ThenBy(x => x.Project.Code.Length)
            .ThenBy(x => x.Project.Code)
            .ThenBy(x => x.Code.Length)
            .ThenBy(x => x.Code)
            .ApplyPaging(pageRequest)
            .Select(x => new MyWorkItemDto(
                new MyWorkItemProjectDto(x.Project.Id, x.Project.Code, x.Project.Name, x.Project.Status),
                x.Id,
                x.Code,
                x.Title,
                x.Status,
                x.Priority,
                x.DueDate,
                x.DueDate != null && x.DueDate < today && !Finished.Contains(x.Status),
                x.WaitsFor.Any(d => !Finished.Contains(d.WaitsFor.Status)),
                x.RequiresApproval,
                x.Milestone == null ? null : x.Milestone.Name))
            .ToListAsync(cancellationToken);

        return new PagedResult<MyWorkItemDto>(items, totalCount);
    }

    public async Task<WorkItemDto> GetAsync(int projectId, int workItemId, CancellationToken cancellationToken)
    {
        await dbContext.GetProjectAsync(projectId, cancellationToken);

        return await dbContext.WorkItems
            .AsNoTracking()
            .Where(x => x.ProjectId == projectId && x.Id == workItemId)
            .Select(ToDto())
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Görev bulunamadı.");
    }

    public async Task<WorkItemDto> CreateAsync(int projectId, SaveWorkItemDto request, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(cancellationToken);
        var project = await dbContext.GetWritableProjectAsync(projectId, cancellationToken);

        if (WorkItemRules.WhyCannotChangeApprovalFlag(false, request.RequiresApproval, user) is { } flagReason)
        {
            throw new ForbiddenException(flagReason);
        }

        var milestoneId = await ResolveMilestoneAsync(projectId, request.MilestoneId, null, "milestoneId", cancellationToken);
        var requirementId = await ResolveRequirementAsync(projectId, request.RequirementId, null, cancellationToken);
        var assigneeIds = Distinct(request.AssigneeIds);
        var labelIds = Distinct(request.LabelIds);
        await ValidateAssigneesAsync(assigneeIds, "assigneeIds", cancellationToken);
        await ValidateLabelsAsync(labelIds, "labelIds", cancellationToken);

        var number = await dbContext.WorkItems
            .Where(x => x.ProjectId == projectId)
            .Select(x => x.Code)
            .NextNumberAsync(cancellationToken);

        var item = new WorkItem
        {
            ProjectId = projectId,
            Code = OpenIssueRules.FormatCode(WorkItemRules.CodePrefix, number),
            Status = WorkItemRules.InitialStatus,
            MilestoneId = milestoneId,
            RequirementId = requirementId,
            SortOrder = await NextSortOrderAsync(projectId, milestoneId, cancellationToken),
        };
        ApplyContent(item, request);
        foreach (var userId in assigneeIds)
        {
            item.Assignees.Add(new WorkItemAssignee { ProjectId = projectId, UserId = userId });
        }

        foreach (var labelId in labelIds)
        {
            item.Labels.Add(new WorkItemLabel { ProjectId = projectId, LabelId = labelId });
        }

        dbContext.WorkItems.Add(item);
        await SaveNewAsync(item, cancellationToken);

        await NotifyAssignedAsync(project, item, assigneeIds, user.UserId, cancellationToken);

        return await GetAsync(projectId, item.Id, cancellationToken);
    }

    public async Task<WorkItemDto> UpdateAsync(
        int projectId, int workItemId, SaveWorkItemDto request, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(cancellationToken);
        var project = await dbContext.GetWritableProjectAsync(projectId, cancellationToken);
        var item = await dbContext.WorkItems
            .Include(x => x.Assignees)
            .Include(x => x.Labels)
            .SingleOrDefaultAsync(x => x.ProjectId == projectId && x.Id == workItemId, cancellationToken)
            ?? throw new NotFoundException("Görev bulunamadı.");

        var previousStatus = item.Status;
        var status = request.Status ?? item.Status;

        // 403 first (docs/work-items.md → 3.1, 3.2), then 400.
        if (WorkItemRules.WhyCannotChangeApprovalFlag(item.RequiresApproval, request.RequiresApproval, user) is { } flagReason)
        {
            throw new ForbiddenException(flagReason);
        }

        if (WorkItemRules.WhyCannotChangeStatus(item.Status, status, request.RequiresApproval, user) is { } statusReason)
        {
            throw new ForbiddenException(statusReason);
        }

        var awaited = await AwaitedItemsAsync([item.Id], cancellationToken);
        if (WorkItemRules.WhyWaiting(item.Status, status, awaited[item.Id]) is { } waitingReason)
        {
            throw new BusinessRuleException(waitingReason);
        }

        var milestoneId = await ResolveMilestoneAsync(
            projectId, request.MilestoneId, item.MilestoneId, "milestoneId", cancellationToken);
        item.RequirementId = await ResolveRequirementAsync(projectId, request.RequirementId, item.RequirementId, cancellationToken);
        var assigneeIds = Distinct(request.AssigneeIds);
        var labelIds = Distinct(request.LabelIds);
        var addedAssignees = assigneeIds.Except(item.Assignees.Select(a => a.UserId)).ToList();
        var addedLabels = labelIds.Except(item.Labels.Select(l => l.LabelId)).ToList();
        await ValidateAssigneesAsync(addedAssignees, "assigneeIds", cancellationToken);
        await ValidateLabelsAsync(addedLabels, "labelIds", cancellationToken);

        if (milestoneId != item.MilestoneId)
        {
            item.MilestoneId = milestoneId;
            item.SortOrder = await NextSortOrderAsync(projectId, milestoneId, cancellationToken);
        }

        ApplyContent(item, request);
        ApplyStatus(item, status);
        RemoveAssignees(item, item.Assignees.Where(a => !assigneeIds.Contains(a.UserId)).ToList());
        AddAssignees(item, addedAssignees);
        RemoveLabels(item, item.Labels.Where(l => !labelIds.Contains(l.LabelId)).ToList());
        AddLabels(item, addedLabels);
        await dbContext.SaveChangesAsync(cancellationToken);

        await NotifyAssignedAsync(project, item, addedAssignees, user.UserId, cancellationToken);
        await NotifyStatusAsync(project, [(item, previousStatus)], cancellationToken);

        return await GetAsync(projectId, item.Id, cancellationToken);
    }

    public async Task<BulkResultDto> BulkUpdateAsync(
        int projectId, BulkWorkItemsDto request, CancellationToken cancellationToken)
    {
        var user = await RequireUserAsync(cancellationToken);
        var project = await dbContext.GetWritableProjectAsync(projectId, cancellationToken);

        // [Required] on the DTO guarantees a list.
        var ids = request.WorkItemIds!.Distinct().ToList();
        var items = await dbContext.WorkItems
            .Include(x => x.Assignees)
            .Include(x => x.Labels)
            .Where(x => x.ProjectId == projectId && ids.Contains(x.Id))
            .ToListAsync(cancellationToken);
        if (items.Count != ids.Count)
        {
            throw new NotFoundException("Görev bulunamadı.");
        }

        // What the request asks for is checked once, for all items: a wrong milestone, user or label is the request's error.
        int? milestoneId = null;
        if (request.MilestoneId is { } requestedMilestone)
        {
            milestoneId = await ResolveMilestoneAsync(projectId, requestedMilestone, null, "milestoneId", cancellationToken);
        }

        int? requirementId = null;
        if (request.RequirementId is { } requestedRequirement)
        {
            requirementId = await ResolveRequirementAsync(projectId, requestedRequirement, null, cancellationToken);
        }

        var addAssignees = Distinct(request.AddAssigneeIds);
        var removeAssignees = Distinct(request.RemoveAssigneeIds);
        var addLabels = Distinct(request.AddLabelIds);
        var removeLabels = Distinct(request.RemoveLabelIds);
        await ValidateAssigneesAsync(addAssignees, "addAssigneeIds", cancellationToken);
        await ValidateLabelsAsync(addLabels, "addLabelIds", cancellationToken);

        var awaited = await AwaitedItemsAsync(ids, cancellationToken);
        var currentStatus = awaited.Values.SelectMany(a => a).ToDictionary(a => a.Id, a => a.Status);
        foreach (var item in items)
        {
            currentStatus[item.Id] = item.Status;
        }

        string? Refusal(WorkItem item)
        {
            if (request.Status is not { } to)
            {
                return null;
            }

            var awaitedNow = awaited[item.Id].Select(a => a with { Status = currentStatus[a.Id] });
            return WorkItemRules.WhyCannotChangeStatus(item.Status, to, item.RequiresApproval, user)
                ?? WorkItemRules.WhyWaiting(item.Status, to, awaitedNow);
        }

        // An item may wait for another selected one: once that one is changed, the waiting one is tried again.
        var pending = items.OrderBy(x => x.Code.Length).ThenBy(x => x.Code, StringComparer.Ordinal).ToList();
        var reasons = new Dictionary<int, string>();
        var accepted = new List<WorkItem>();
        bool progressed;
        do
        {
            progressed = false;
            foreach (var item in pending.ToList())
            {
                if (Refusal(item) is { } reason)
                {
                    reasons[item.Id] = reason;
                    continue;
                }

                if (request.Status is { } to)
                {
                    currentStatus[item.Id] = to;
                }

                reasons.Remove(item.Id);
                pending.Remove(item);
                accepted.Add(item);
                progressed = true;
            }
        }
        while (progressed && pending.Count > 0);

        var previousStatuses = accepted.Select(x => (x, x.Status)).ToList();
        var nextSortOrder = request.MilestoneId is null
            ? 0
            : await NextSortOrderAsync(projectId, milestoneId, cancellationToken);
        var addedPerItem = new Dictionary<WorkItem, List<int>>();
        foreach (var item in accepted)
        {
            if (request.Status is { } status)
            {
                ApplyStatus(item, status);
            }

            if (request.Priority is { } priority)
            {
                item.Priority = priority;
            }

            if (request.MilestoneId is not null && item.MilestoneId != milestoneId)
            {
                item.MilestoneId = milestoneId;
                item.SortOrder = nextSortOrder++;
            }

            if (request.RequirementId is not null)
            {
                item.RequirementId = requirementId;
            }

            if (request.ClearDueDate)
            {
                item.DueDate = null;
            }
            else if (request.DueDate is { } dueDate)
            {
                item.DueDate = dueDate;
            }

            var added = addAssignees.Except(item.Assignees.Select(a => a.UserId)).ToList();
            AddAssignees(item, added);
            RemoveAssignees(item, item.Assignees.Where(a => removeAssignees.Contains(a.UserId) && !added.Contains(a.UserId)).ToList());
            AddLabels(item, addLabels.Except(item.Labels.Select(l => l.LabelId)).ToList());
            RemoveLabels(item, item.Labels.Where(l => removeLabels.Contains(l.LabelId) && !addLabels.Contains(l.LabelId)).ToList());
            addedPerItem[item] = added;
        }

        // One save: every accepted change is written together or not at all.
        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var (item, added) in addedPerItem)
        {
            await NotifyAssignedAsync(project, item, added, user.UserId, cancellationToken);
        }

        await NotifyStatusAsync(project, previousStatuses, cancellationToken);

        return new BulkResultDto(
            accepted.OrderBy(x => x.Code.Length).ThenBy(x => x.Code, StringComparer.Ordinal).Select(x => x.Code).ToList(),
            pending.Select(x => new BulkSkippedDto(x.Code, reasons[x.Id])).ToList());
    }

    public async Task ReorderAsync(int projectId, WorkItemOrderDto request, CancellationToken cancellationToken)
    {
        await RequireUserAsync(cancellationToken);
        await dbContext.GetWritableProjectAsync(projectId, cancellationToken);

        int? milestoneId = request.MilestoneId is null or 0 ? null : request.MilestoneId;
        var milestoneIsActive = true;
        if (milestoneId is { } id)
        {
            milestoneIsActive = await dbContext.Milestones
                .Where(m => m.ProjectId == projectId && m.Id == id)
                .Select(m => (bool?)m.IsActive)
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Aşama bulunamadı.");
        }

        // [Required] on the DTO guarantees a list.
        var ids = request.WorkItemIds!;
        if (ids.Distinct().Count() != ids.Count)
        {
            throw new BusinessRuleException("Her görev bir kez gönderilmelidir.");
        }

        var items = await dbContext.WorkItems
            .Where(x => x.ProjectId == projectId && (ids.Contains(x.Id) || x.MilestoneId == milestoneId))
            .ToListAsync(cancellationToken);
        var listed = ids.Select(i => items.SingleOrDefault(x => x.Id == i) ?? throw new NotFoundException("Görev bulunamadı."))
            .ToList();

        if (!milestoneIsActive && listed.Any(x => x.MilestoneId != milestoneId))
        {
            throw new FieldValidationException(new Dictionary<string, string[]> { ["milestoneId"] = [InactiveMilestone] });
        }

        // The group's items that were not sent keep their order after the sent ones.
        var rest = items.Where(x => x.MilestoneId == milestoneId && !ids.Contains(x.Id)).OrderBy(x => x.SortOrder).ThenBy(x => x.Id);
        var order = 1;
        foreach (var item in listed.Concat(rest))
        {
            item.MilestoneId = milestoneId;
            item.SortOrder = order++;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task AddWaitsForAsync(
        int projectId, int workItemId, AddWaitsForDto request, CancellationToken cancellationToken)
    {
        await EnsureCanEditLinksAsync(cancellationToken);
        await dbContext.GetWritableProjectAsync(projectId, cancellationToken);

        var item = await RefAsync(x => x.ProjectId == projectId && x.Id == workItemId, cancellationToken)
            ?? throw new NotFoundException("Görev bulunamadı.");
        // Found in any project of the company, so an item of another project gets its own message (400) instead of 404.
        // [Required] on the DTO guarantees a value.
        var waitsForId = request.WaitsForId!.Value;
        var awaited = await RefAsync(x => x.Id == waitsForId, cancellationToken)
            ?? throw new NotFoundException("Beklenen görev bulunamadı.");

        var links = await dbContext.WorkItemDependencies
            .AsNoTracking()
            .Where(d => d.ProjectId == projectId)
            .Select(d => new WorkItemLink(d.WorkItemId, d.WaitsForId))
            .ToListAsync(cancellationToken);

        if (WorkItemRules.WhyCannotLink(item, awaited, links) is { } reason)
        {
            throw new BusinessRuleException(reason);
        }

        dbContext.WorkItemDependencies.Add(new WorkItemDependency
        {
            ProjectId = projectId,
            WorkItemId = item.Id,
            WaitsForId = awaited.Id,
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveWaitsForAsync(int projectId, int workItemId, int waitsForId, CancellationToken cancellationToken)
    {
        await EnsureCanEditLinksAsync(cancellationToken);
        await dbContext.GetWritableProjectAsync(projectId, cancellationToken);

        if (!await dbContext.WorkItems.AnyAsync(x => x.ProjectId == projectId && x.Id == workItemId, cancellationToken))
        {
            throw new NotFoundException("Görev bulunamadı.");
        }

        var link = await dbContext.WorkItemDependencies.SingleOrDefaultAsync(
                d => d.ProjectId == projectId && d.WorkItemId == workItemId && d.WaitsForId == waitsForId, cancellationToken)
            ?? throw new NotFoundException("Bağlantı bulunamadı.");

        dbContext.WorkItemDependencies.Remove(link);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    // ---- Helpers ----

    private async Task<UserAccess> RequireUserAsync(CancellationToken cancellationToken) =>
        await dbContext.LoadAccessAsync(currentUser.UserId, cancellationToken)
        ?? throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");

    private async Task EnsureCanEditLinksAsync(CancellationToken cancellationToken)
    {
        if (WorkItemRules.WhyCannotEditLinks(await RequireUserAsync(cancellationToken)) is { } reason)
        {
            throw new ForbiddenException(reason);
        }
    }

    private static List<int> Distinct(List<int>? ids) => ids?.Distinct().ToList() ?? [];

    private Task<WorkItemRef?> RefAsync(Expression<Func<WorkItem, bool>> predicate, CancellationToken cancellationToken) =>
        dbContext.WorkItems
            .AsNoTracking()
            .Where(predicate)
            .Select(x => new WorkItemRef(x.Id, x.ProjectId, x.Code, x.Title, x.Status))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>The items each of the given items waits for, with their current status.</summary>
    private async Task<Dictionary<int, List<WorkItemRef>>> AwaitedItemsAsync(
        IReadOnlyCollection<int> workItemIds, CancellationToken cancellationToken)
    {
        var links = await dbContext.WorkItemDependencies
            .AsNoTracking()
            .Where(d => workItemIds.Contains(d.WorkItemId))
            .Select(d => new
            {
                d.WorkItemId,
                Awaited = new WorkItemRef(d.WaitsFor.Id, d.WaitsFor.ProjectId, d.WaitsFor.Code, d.WaitsFor.Title, d.WaitsFor.Status),
            })
            .ToListAsync(cancellationToken);

        return workItemIds.ToDictionary(
            id => id,
            id => links.Where(l => l.WorkItemId == id).Select(l => l.Awaited).ToList());
    }

    /// <summary>
    /// The milestone an item goes into: null for none (null or 0). It must be a milestone of the project and active,
    /// except the one the item is already in (an item stays in a milestone that was made inactive).
    /// </summary>
    private async Task<int?> ResolveMilestoneAsync(
        int projectId, int? requested, int? current, string field, CancellationToken cancellationToken)
    {
        if (requested is null or 0)
        {
            return null;
        }

        if (requested == current)
        {
            return current;
        }

        var isActive = await dbContext.Milestones
            .Where(m => m.ProjectId == projectId && m.Id == requested)
            .Select(m => (bool?)m.IsActive)
            .SingleOrDefaultAsync(cancellationToken);

        return isActive switch
        {
            null => throw FieldError(field, "Aşama bulunamadı."),
            false => throw FieldError(field, InactiveMilestone),
            true => requested,
        };
    }

    public const string RequirementNotFound = "Gereksinim bulunamadı.";
    public const string CancelledRequirement = "İptal edilmiş gereksinime görev bağlanamaz.";

    /// <summary>
    /// The requirement an item is done for: null for none (null or 0). It must be a requirement of the project and not
    /// cancelled, except the one the item already has (it stays when the requirement is cancelled later).
    /// </summary>
    private async Task<int?> ResolveRequirementAsync(
        int projectId, int? requested, int? current, CancellationToken cancellationToken)
    {
        if (requested is null or 0)
        {
            return null;
        }

        if (requested == current)
        {
            return current;
        }

        var status = await dbContext.Requirements
            .Where(r => r.ProjectId == projectId && r.Id == requested)
            .Select(r => (RequirementStatus?)r.Status)
            .SingleOrDefaultAsync(cancellationToken);

        return status switch
        {
            null => throw FieldError("requirementId", RequirementNotFound),
            RequirementStatus.Cancelled => throw FieldError("requirementId", CancelledRequirement),
            _ => requested,
        };
    }

    /// <summary>New assignees are active users of the company (the query filter hides other companies' users).</summary>
    private async Task ValidateAssigneesAsync(List<int> userIds, string field, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return;
        }

        var found = await dbContext.Users.CountAsync(u => userIds.Contains(u.Id) && u.IsActive, cancellationToken);
        if (found != userIds.Count)
        {
            throw FieldError(field, NotAnActiveUser);
        }
    }

    /// <summary>New labels are active labels of the company; one already on the item may stay after it is made inactive.</summary>
    private async Task ValidateLabelsAsync(List<int> labelIds, string field, CancellationToken cancellationToken)
    {
        if (labelIds.Count == 0)
        {
            return;
        }

        var labels = await dbContext.Labels
            .AsNoTracking()
            .Where(l => labelIds.Contains(l.Id))
            .Select(l => l.IsActive)
            .ToListAsync(cancellationToken);

        if (labels.Count != labelIds.Count)
        {
            throw FieldError(field, "Etiket bulunamadı.");
        }

        if (labels.Contains(false))
        {
            throw FieldError(field, InactiveLabel);
        }
    }

    private static FieldValidationException FieldError(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });

    private async Task<int> NextSortOrderAsync(int projectId, int? milestoneId, CancellationToken cancellationToken) =>
        (await dbContext.WorkItems
            .Where(x => x.ProjectId == projectId && x.MilestoneId == milestoneId)
            .MaxAsync(x => (int?)x.SortOrder, cancellationToken) ?? 0) + 1;

    private static void ApplyContent(WorkItem item, SaveWorkItemDto request)
    {
        // [Required] on the DTO guarantees a title.
        item.Title = request.Title!.Trim();
        item.Description = OpenIssueRules.Clean(request.Description);
        item.Priority = request.Priority ?? WorkItemPriority.None;
        item.DueDate = request.DueDate;
        item.RequiresApproval = request.RequiresApproval;
    }

    private void ApplyStatus(WorkItem item, WorkItemStatus status)
    {
        if (item.Status == status)
        {
            return;
        }

        var timestamps = WorkItemRules.TimestampsAfter(
            status, new WorkItemTimestamps(item.CompletedAt, item.CanceledAt), timeProvider.GetUtcNow().UtcDateTime);
        item.Status = status;
        item.CompletedAt = timestamps.CompletedAt;
        item.CanceledAt = timestamps.CanceledAt;
    }

    private static void AddAssignees(WorkItem item, IEnumerable<int> userIds)
    {
        foreach (var userId in userIds)
        {
            item.Assignees.Add(new WorkItemAssignee { ProjectId = item.ProjectId, UserId = userId });
        }
    }

    /// <summary>Link rows are removed (docs/work-items.md → İlişki tabloları); the audit log keeps the removal.</summary>
    private void RemoveAssignees(WorkItem item, IReadOnlyList<WorkItemAssignee> rows)
    {
        foreach (var row in rows)
        {
            item.Assignees.Remove(row);
            dbContext.WorkItemAssignees.Remove(row);
        }
    }

    private static void AddLabels(WorkItem item, IEnumerable<int> labelIds)
    {
        foreach (var labelId in labelIds)
        {
            item.Labels.Add(new WorkItemLabel { ProjectId = item.ProjectId, LabelId = labelId });
        }
    }

    private void RemoveLabels(WorkItem item, IReadOnlyList<WorkItemLabel> rows)
    {
        foreach (var row in rows)
        {
            item.Labels.Remove(row);
            dbContext.WorkItemLabels.Remove(row);
        }
    }

    /// <summary>"GRV-012 Kapsam onaylanır görevine sorumlu olarak eklendiniz." — nobody hears about adding themselves.</summary>
    private async Task NotifyAssignedAsync(
        ProjectRef project, WorkItem item, IReadOnlyCollection<int> addedUserIds, int actingUserId,
        CancellationToken cancellationToken)
    {
        var recipients = addedUserIds.Where(id => id != actingUserId).ToList();
        if (recipients.Count > 0)
        {
            await notifications.NotifyUsersAsync(
                recipients, project.Id, $"{item.Code} {item.Title} görevine sorumlu olarak eklendiniz.", cancellationToken);
        }
    }

    /// <summary>
    /// After status changes (docs/work-items.md → 7): an item marked "Onay gerekir" that moved to In Review waits for the
    /// approvers; an item that has just finished lets the not yet started items waiting only for finished ones begin.
    /// </summary>
    private async Task NotifyStatusAsync(
        ProjectRef project, IReadOnlyList<(WorkItem Item, WorkItemStatus Previous)> changes, CancellationToken cancellationToken)
    {
        foreach (var (item, previous) in changes)
        {
            if (item.RequiresApproval && item.Status == WorkItemStatus.InReview && previous != WorkItemStatus.InReview)
            {
                await notifications.NotifyPermissionAsync(
                    Permission.Approval, project.Id, $"{item.Code} {item.Title} görevi onayınızı bekliyor.", cancellationToken);
            }
        }

        var finishedIds = changes.Where(c => WorkItemRules.JustFinished(c.Previous, c.Item.Status)).Select(c => c.Item.Id).ToList();
        if (finishedIds.Count == 0)
        {
            return;
        }

        var waiting = await dbContext.WorkItems
            .AsNoTracking()
            .Where(x => NotStarted.Contains(x.Status) && x.WaitsFor.Any(d => finishedIds.Contains(d.WaitsForId)))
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
                w.AssigneeIds, project.Id, $"{w.Code} {w.Title} görevi artık başlayabilir.", cancellationToken);
        }
    }

    /// <summary>
    /// Saves a new item. Codes come from "highest + 1", so two items saved at the same moment
    /// can get the same code; the unique index stops the second one and the user is asked to try again.
    /// </summary>
    private async Task SaveNewAsync(WorkItem item, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            var codeTaken = await dbContext.WorkItems
                .AsNoTracking()
                .AnyAsync(x => x.ProjectId == item.ProjectId && x.Code == item.Code && x.Id != item.Id, cancellationToken);

            if (codeTaken)
            {
                throw new ConflictException("Kayıt numarası çakıştı. Lütfen tekrar deneyin.");
            }

            throw;
        }
    }

    private Expression<Func<WorkItem, WorkItemDto>> ToDto() =>
        x => new WorkItemDto(
            x.Id,
            x.ProjectId,
            x.Code,
            x.Title,
            x.Description,
            x.Status,
            x.Priority,
            x.DueDate,
            x.MilestoneId,
            x.SortOrder,
            x.RequiresApproval,
            x.WaitsFor.Any(d => !Finished.Contains(d.WaitsFor.Status)),
            x.Assignees
                .OrderBy(a => a.User.FullName)
                .Select(a => new UserSummaryDto(a.User.Id, a.User.FullName))
                .ToList(),
            x.Labels
                .OrderBy(l => l.Label.Name)
                .Select(l => new LabelSummaryDto(l.Label.Id, l.Label.Name, l.Label.Color))
                .ToList(),
            x.WaitsFor
                .OrderBy(d => d.WaitsFor.Code.Length).ThenBy(d => d.WaitsFor.Code)
                .Select(d => new WorkItemLinkDto(d.WaitsFor.Id, d.WaitsFor.Code, d.WaitsFor.Title, d.WaitsFor.Status))
                .ToList(),
            x.WaitedBy
                .OrderBy(d => d.WorkItem.Code.Length).ThenBy(d => d.WorkItem.Code)
                .Select(d => new WorkItemLinkDto(d.WorkItem.Id, d.WorkItem.Code, d.WorkItem.Title, d.WorkItem.Status))
                .ToList(),
            // Removed attachments are kept but not listed (karar 13a); the newest first.
            x.Attachments
                .Where(a => a.RemovedAt == null)
                .OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.Id)
                .Select(a => new AttachmentDto(
                    a.Id,
                    a.FileName,
                    a.ContentType,
                    a.SizeBytes,
                    dbContext.Users.Where(u => u.Id == a.CreatedById).Select(u => new UserSummaryDto(u.Id, u.FullName)).First(),
                    a.CreatedAt))
                .ToList(),
            x.CompletedAt,
            x.CanceledAt,
            dbContext.Users
                .Where(u => u.Id == x.CreatedById)
                .Select(u => new UserSummaryDto(u.Id, u.FullName))
                .First(),
            x.CreatedAt,
            dbContext.Users
                .Where(u => u.Id == x.UpdatedById)
                .Select(u => new UserSummaryDto(u.Id, u.FullName))
                .FirstOrDefault(),
            x.UpdatedAt,
            x.Requirement == null ? null : new WorkItemRequirementDto(x.Requirement.Id, x.Requirement.Code, x.Requirement.Title));
}
