using Isdlc.Application.Audit.Dtos;
using Isdlc.Application.Common;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Domain.Audit;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Audit;

public class AuditService(IApplicationDbContext dbContext) : IAuditService
{
    // EntityName values written by AuditLogInterceptor (the entity class names).
    private const string ProjectEntity = "Project";
    private const string OpenIssueEntity = "OpenIssue";
    private const string MeetingEntity = "Meeting";
    private const string RequirementEntity = "Requirement";
    private const string RiskEntity = "Risk";
    private const string WorkItemEntity = "WorkItem";
    private const string MilestoneEntity = "Milestone";
    private const string AttachmentEntity = "Attachment";

    /// <summary>A work item's link rows (Faz 8): deleted when removed, so their log is found by the ids in the changes.</summary>
    private static readonly string[] WorkItemLinkEntities = ["WorkItemAssignee", "WorkItemLabel", "WorkItemDependency"];

    public async Task<PagedResult<AuditLogDto>> ListProjectLogAsync(
        int projectId, AuditLogFilter filter, PageRequest pageRequest, CancellationToken cancellationToken)
    {
        await dbContext.GetProjectAsync(projectId, cancellationToken);

        var query = dbContext.AuditLogs.AsNoTracking().Where(a => a.ProjectId == projectId);
        if (!string.IsNullOrWhiteSpace(filter.EntityType))
        {
            query = query.Where(a => a.EntityName == filter.EntityType);
        }

        if (filter.WorkItemId is { } workItemId)
        {
            query = await WorkItemRowsAsync(query, projectId, workItemId, cancellationToken);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.Id)
            .ApplyPaging(pageRequest)
            .Select(a => new
            {
                a.Id,
                a.EntityName,
                a.EntityId,
                a.Action,
                a.Changes,
                PerformedBy = new UserSummaryDto(a.User.Id, a.User.FullName),
                a.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        var fieldsByRow = rows.ToDictionary(r => r.Id, r => AuditChangeReader.Read(r.Changes));
        var allFields = fieldsByRow.Values.SelectMany(f => f).ToList();
        var names = await LoadReferenceNamesAsync(allFields, cancellationToken);
        var codes = await LoadRecordCodesAsync(rows.Select(r => (r.EntityName, r.EntityId)).ToList(), cancellationToken);

        var items = rows.Select(r => new AuditLogDto(
                r.Id,
                r.EntityName,
                r.EntityId,
                codes.GetValueOrDefault((r.EntityName, r.EntityId)) ?? LinkRowCode(r.EntityName, fieldsByRow[r.Id], names),
                r.Action,
                fieldsByRow[r.Id]
                    .Select(f => new AuditFieldChangeDto(f.Name, names.Readable(f.Name, f.Old), names.Readable(f.Name, f.New)))
                    .ToList(),
                r.PerformedBy,
                r.CreatedAt))
            .ToList();

        return new PagedResult<AuditLogDto>(items, totalCount);
    }

    /// <summary>
    /// The work item's own rows and the link rows that name it: its assignees, labels, the items it waits for and those
    /// waiting for it. Link rows are few per project, so they are read and matched here rather than in SQL on the JSON.
    /// </summary>
    private async Task<IQueryable<AuditLog>> WorkItemRowsAsync(
        IQueryable<AuditLog> query, int projectId, int workItemId, CancellationToken cancellationToken)
    {
        if (!await dbContext.WorkItems.AnyAsync(w => w.Id == workItemId && w.ProjectId == projectId, cancellationToken))
        {
            throw new NotFoundException("Görev bulunamadı.");
        }

        var linkRows = await query
            .Where(a => WorkItemLinkEntities.Contains(a.EntityName))
            .Select(a => new { a.Id, a.Changes })
            .ToListAsync(cancellationToken);

        var linkIds = linkRows
            .Where(r => AuditChangeReader.Read(r.Changes).Any(f =>
                AuditChangeReader.WorkItemFields.Contains(f.Name)
                && (AuditChangeReader.IdOf(f.Old) == workItemId || AuditChangeReader.IdOf(f.New) == workItemId)))
            .Select(r => r.Id)
            .ToList();

        // Attachments are never deleted, so their rows (added, removed) are found by the item's attachment ids (B5).
        var attachmentIds = await dbContext.Attachments
            .Where(x => x.WorkItemId == workItemId)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        return query.Where(a => (a.EntityName == WorkItemEntity && a.EntityId == workItemId)
            || linkIds.Contains(a.Id)
            || (a.EntityName == AttachmentEntity && attachmentIds.Contains(a.EntityId)));
    }

    /// <summary>A link row is known by its work item's code (the row itself may be gone).</summary>
    private static string? LinkRowCode(string entityName, IReadOnlyList<AuditChangeReader.Field> fields, ReferenceNames names)
    {
        if (!WorkItemLinkEntities.Contains(entityName))
        {
            return null;
        }
        var field = fields.FirstOrDefault(f => f.Name == AuditChangeReader.WorkItemField);
        return field is null ? null : names.Readable(field.Name, field.New ?? field.Old);
    }

    /// <summary>
    /// Names for the ids in reference fields of this page, loaded with one query per kind.
    /// A record that cannot be found keeps its id, so nothing in the history is hidden.
    /// </summary>
    private async Task<ReferenceNames> LoadReferenceNamesAsync(
        IReadOnlyList<AuditChangeReader.Field> fields, CancellationToken cancellationToken)
    {
        List<int> IdsOf(Func<string, bool> isField) => fields
            .Where(f => isField(f.Name))
            .SelectMany(f => new[] { AuditChangeReader.IdOf(f.Old), AuditChangeReader.IdOf(f.New) })
            .OfType<int>()
            .Distinct()
            .ToList();

        var userIds = IdsOf(AuditChangeReader.UserFields.Contains);
        var meetingIds = IdsOf(name => name == AuditChangeReader.MeetingField);
        var labelIds = IdsOf(name => name == AuditChangeReader.LabelField);
        var milestoneIds = IdsOf(name => name == AuditChangeReader.MilestoneField);
        var requirementTypeIds = IdsOf(name => name == AuditChangeReader.RequirementTypeField);
        var riskCategoryIds = IdsOf(name => name == AuditChangeReader.RiskCategoryField);
        var requirementIds = IdsOf(name => name == AuditChangeReader.RequirementField);
        var workItemIds = IdsOf(AuditChangeReader.WorkItemFields.Contains);

        return new ReferenceNames(
            Users: userIds.Count == 0 ? [] : await dbContext.Users.AsNoTracking()
                .Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, cancellationToken),
            Meetings: meetingIds.Count == 0 ? [] : await dbContext.Meetings.AsNoTracking()
                .Where(m => meetingIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Code, cancellationToken),
            Labels: labelIds.Count == 0 ? [] : await dbContext.Labels.AsNoTracking()
                .Where(l => labelIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, l => l.Name, cancellationToken),
            Milestones: milestoneIds.Count == 0 ? [] : await dbContext.Milestones.AsNoTracking()
                .Where(m => milestoneIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Name, cancellationToken),
            RequirementTypes: requirementTypeIds.Count == 0 ? [] : await dbContext.RequirementTypes.AsNoTracking()
                .Where(t => requirementTypeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken),
            RiskCategories: riskCategoryIds.Count == 0 ? [] : await dbContext.RiskCategories.AsNoTracking()
                .Where(c => riskCategoryIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken),
            Requirements: requirementIds.Count == 0 ? [] : await dbContext.Requirements.AsNoTracking()
                .Where(r => requirementIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Code, cancellationToken),
            WorkItems: workItemIds.Count == 0 ? [] : await dbContext.WorkItems.AsNoTracking()
                .Where(w => workItemIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, w => w.Code, cancellationToken));
    }

    /// <summary>The code users know each record by: AK-003, TT-002, the project code, the document's name.</summary>
    private async Task<Dictionary<(string Entity, int Id), string>> LoadRecordCodesAsync(
        IReadOnlyList<(string Entity, int Id)> records, CancellationToken cancellationToken)
    {
        List<int> IdsOf(string entity) => records.Where(r => r.Entity == entity).Select(r => r.Id).Distinct().ToList();

        var codes = new Dictionary<(string, int), string>();
        void Add(string entity, Dictionary<int, string> byId)
        {
            foreach (var (id, code) in byId)
            {
                codes[(entity, id)] = code;
            }
        }

        if (IdsOf(ProjectEntity) is { Count: > 0 } projectIds)
        {
            Add(ProjectEntity, await dbContext.Projects.AsNoTracking()
                .Where(p => projectIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Code, cancellationToken));
        }

        if (IdsOf(OpenIssueEntity) is { Count: > 0 } issueIds)
        {
            Add(OpenIssueEntity, await dbContext.OpenIssues.AsNoTracking()
                .Where(x => issueIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Code, cancellationToken));
        }

        if (IdsOf(MeetingEntity) is { Count: > 0 } meetingIds)
        {
            Add(MeetingEntity, await dbContext.Meetings.AsNoTracking()
                .Where(m => meetingIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Code, cancellationToken));
        }

        if (IdsOf(RequirementEntity) is { Count: > 0 } requirementIds)
        {
            Add(RequirementEntity, await dbContext.Requirements.AsNoTracking()
                .Where(r => requirementIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Code, cancellationToken));
        }

        if (IdsOf(RiskEntity) is { Count: > 0 } riskIds)
        {
            Add(RiskEntity, await dbContext.Risks.AsNoTracking()
                .Where(r => riskIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Code, cancellationToken));
        }

        if (IdsOf(WorkItemEntity) is { Count: > 0 } itemIds)
        {
            Add(WorkItemEntity, await dbContext.WorkItems.AsNoTracking()
                .Where(w => itemIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, w => w.Code, cancellationToken));
        }

        if (IdsOf(MilestoneEntity) is { Count: > 0 } milestoneIds)
        {
            Add(MilestoneEntity, await dbContext.Milestones.AsNoTracking()
                .Where(m => milestoneIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.Name, cancellationToken));
        }

        if (IdsOf(AttachmentEntity) is { Count: > 0 } attachmentIds)
        {
            // An attachment is known by its file name; removed ones too, since they are only marked.
            Add(AttachmentEntity, await dbContext.Attachments.AsNoTracking()
                .Where(x => attachmentIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.FileName, cancellationToken));
        }

        return codes;
    }

    private sealed record ReferenceNames(
        Dictionary<int, string> Users,
        Dictionary<int, string> Meetings,
        Dictionary<int, string> Labels,
        Dictionary<int, string> Milestones,
        Dictionary<int, string> RequirementTypes,
        Dictionary<int, string> RiskCategories,
        Dictionary<int, string> Requirements,
        Dictionary<int, string> WorkItems)
    {
        /// <summary>The value as people read it: a name or code for a reference field, otherwise unchanged.</summary>
        public string? Readable(string field, string? value)
        {
            if (AuditChangeReader.IdOf(value) is not { } id)
            {
                return value;
            }

            // Rows written before the interceptor fix may hold EF's temporary negative id for a record saved
            // in the same transaction; it never pointed to a real record, so it is shown as unknown.
            if (id < 0 && IsReference(field))
            {
                return null;
            }

            var names = field switch
            {
                _ when AuditChangeReader.UserFields.Contains(field) => Users,
                AuditChangeReader.MeetingField => Meetings,
                AuditChangeReader.LabelField => Labels,
                AuditChangeReader.MilestoneField => Milestones,
                AuditChangeReader.RequirementTypeField => RequirementTypes,
                AuditChangeReader.RiskCategoryField => RiskCategories,
                AuditChangeReader.RequirementField => Requirements,
                _ when AuditChangeReader.WorkItemFields.Contains(field) => WorkItems,
                _ => null,
            };

            return names is not null && names.TryGetValue(id, out var name) ? name : value;
        }

        private static bool IsReference(string field) =>
            AuditChangeReader.UserFields.Contains(field)
            || AuditChangeReader.WorkItemFields.Contains(field)
            || field is AuditChangeReader.StepField or AuditChangeReader.MeetingField or AuditChangeReader.DocumentTypeField
                or AuditChangeReader.LabelField or AuditChangeReader.MilestoneField
                or AuditChangeReader.RequirementTypeField or AuditChangeReader.RiskCategoryField
                or AuditChangeReader.RequirementField;
    }
}
