import { UserSummary } from '../../../shared/models/user-summary';
import { Attachment } from './attachment';

/** Fixed statuses (karar 3). Contract: docs/work-items.md → 3.1 */
export type WorkItemStatus = 'Backlog' | 'Todo' | 'InProgress' | 'InReview' | 'Done' | 'Canceled' | 'Duplicate';
export type WorkItemStatusCategory = 'Waiting' | 'NotStarted' | 'Started' | 'Completed' | 'Canceled';
export type WorkItemPriority = 'None' | 'Urgent' | 'High' | 'Medium' | 'Low';

/** In the order the list groups and the board columns show them. */
export const WORK_ITEM_STATUSES: readonly WorkItemStatus[] =
    ['Backlog', 'Todo', 'InProgress', 'InReview', 'Done', 'Canceled', 'Duplicate'];

export const WORK_ITEM_STATUS_LABELS: Record<WorkItemStatus, string> = {
    Backlog: 'Bekleyen',
    Todo: 'Yapılacak',
    InProgress: 'Devam Ediyor',
    InReview: 'İncelemede',
    Done: 'Tamamlandı',
    Canceled: 'İptal Edildi',
    Duplicate: 'Mükerrer',
};

/** The step after a status on the way to Tamamlandı; null when the item is finished or canceled. */
export function nextStatus(status: WorkItemStatus): WorkItemStatus | null {
    const last = WORK_ITEM_STATUSES.indexOf('Done');
    const index = WORK_ITEM_STATUSES.indexOf(status);
    return index < last ? WORK_ITEM_STATUSES[index + 1] : null;
}

/** The same as the backend's WorkItemRules.CategoryOf. */
export const WORK_ITEM_STATUS_CATEGORIES: Record<WorkItemStatus, WorkItemStatusCategory> = {
    Backlog: 'Waiting',
    Todo: 'NotStarted',
    InProgress: 'Started',
    InReview: 'Started',
    Done: 'Completed',
    Canceled: 'Canceled',
    Duplicate: 'Canceled',
};

export const WORK_ITEM_PRIORITIES: readonly WorkItemPriority[] = ['Urgent', 'High', 'Medium', 'Low', 'None'];

export const WORK_ITEM_PRIORITY_LABELS: Record<WorkItemPriority, string> = {
    None: 'Öncelik yok',
    Urgent: 'Acil',
    High: 'Yüksek',
    Medium: 'Orta',
    Low: 'Düşük',
};

export interface LabelSummary {
    id: number;
    name: string;
    color: string;
}

/** The requirement a work item is done for (Azure DevOps: the User Story a Task is a child of). */
export interface WorkItemRequirement {
    id: number;
    code: string;
    title: string;
}

/** A work item named in another one's waiting links, or under the requirement it is done for. */
export interface WorkItemLink {
    id: number;
    code: string;
    title: string;
    status: WorkItemStatus;
}

/** A row of GET /api/v1/projects/{projectId}/work-items. */
export interface WorkItemListItem {
    id: number;
    code: string;
    title: string;
    status: WorkItemStatus;
    statusCategory: WorkItemStatusCategory;
    priority: WorkItemPriority;
    dueDate: string | null;
    milestoneId: number | null;
    sortOrder: number;
    requiresApproval: boolean;
    /** At least one of the items it waits for is not finished: the list shows a lock. */
    isBlocked: boolean;
    assignees: UserSummary[];
    labels: LabelSummary[];
    /** Attachments not removed; the list shows a paper clip with the count. */
    attachmentCount: number;
    requirement: WorkItemRequirement | null;
}

export interface WorkItem extends WorkItemListItem {
    projectId: number;
    description: string | null;
    waitsFor: WorkItemLink[];
    waitedBy: WorkItemLink[];
    /** Not removed ones, the newest first. */
    attachments: Attachment[];
    completedAt: string | null;
    canceledAt: string | null;
    createdBy: UserSummary;
    createdAt: string;
    updatedBy: UserSummary | null;
    updatedAt: string | null;
}

/** List filters; milestoneId 0 lists the items without a milestone, requirementId 0 those without a requirement. */
export interface WorkItemFilter {
    milestoneId?: number;
    labelId?: number;
    assigneeId?: number;
    requirementId?: number;
    q?: string;
}

/** POST (a new item always starts as Backlog) and PUT (the form, which also sends the status). */
export interface SaveWorkItem {
    title: string;
    description: string | null;
    milestoneId: number | null;
    /** A requirement of the same project; a newly chosen one must not be cancelled. */
    requirementId: number | null;
    priority: WorkItemPriority;
    dueDate: string | null;
    assigneeIds: number[];
    labelIds: number[];
    requiresApproval: boolean;
    status?: WorkItemStatus;
}

/** POST .../bulk: a field left out is not changed; milestoneId 0 takes the items out of their milestone, requirementId 0 off their requirement. */
export interface BulkWorkItems {
    workItemIds: number[];
    status?: WorkItemStatus;
    priority?: WorkItemPriority;
    milestoneId?: number;
    requirementId?: number;
    dueDate?: string;
    clearDueDate?: boolean;
    addAssigneeIds?: number[];
    removeAssigneeIds?: number[];
    addLabelIds?: number[];
    removeLabelIds?: number[];
}

/** The codes that changed and those left unchanged with the reason (karar 7d). */
export interface BulkResult {
    updated: string[];
    skipped: { code: string; reason: string }[];
}

export interface MilestoneCounts {
    waiting: number;
    notStarted: number;
    started: number;
    completed: number;
    canceled: number;
}

export interface Milestone {
    id: number;
    name: string;
    description: string | null;
    targetDate: string | null;
    sortOrder: number;
    isActive: boolean;
    counts: MilestoneCounts;
}

export interface SaveMilestone {
    name: string;
    description: string | null;
    targetDate: string | null;
}

/** A group of the list: a status, or a milestone (null: the items without one). */
export interface WorkItemGroup {
    key: string;
    title: string;
    /** For a milestone group, where dropped items move and the order call is sent. */
    milestoneId: number | null;
    status: WorkItemStatus | null;
    /** A milestone group offers "+ Görev"; an inactive milestone takes no new items. */
    acceptsNew: boolean;
    items: WorkItemListItem[];
}

/** Every status, in order, with the items in it; empty statuses are kept so the board shows all columns. */
export function groupByStatus(items: readonly WorkItemListItem[]): WorkItemGroup[] {
    return WORK_ITEM_STATUSES.map(status => ({
        key: status,
        title: WORK_ITEM_STATUS_LABELS[status],
        milestoneId: null,
        status,
        acceptsNew: false,
        items: items.filter(i => i.status === status),
    }));
}

/**
 * The milestones in their order (an inactive one only while it still holds items), then the items without a
 * milestone. The API lists items in this order already; the items keep it.
 */
export function groupByMilestone(items: readonly WorkItemListItem[], milestones: readonly Milestone[]): WorkItemGroup[] {
    const groups: WorkItemGroup[] = milestones
        .map(m => ({
            key: `m${m.id}`,
            title: m.isActive ? m.name : `${m.name} (pasif)`,
            milestoneId: m.id,
            status: null,
            acceptsNew: m.isActive,
            items: items.filter(i => i.milestoneId === m.id),
        }))
        .filter((g, index) => milestones[index].isActive || g.items.length > 0);

    groups.push({
        key: 'none',
        title: 'Aşamasız',
        milestoneId: null,
        status: null,
        acceptsNew: true,
        items: items.filter(i => i.milestoneId === null || !milestones.some(m => m.id === i.milestoneId)),
    });
    return groups;
}

/**
 * The item "Önceki göreve bağla" links to (karar 7c): the one just before it in its milestone group, or, for a new
 * item, the last item of the group it is added to. null when there is none.
 */
export function previousItemOf(
    items: readonly WorkItemListItem[], milestoneId: number | null, workItemId: number | null,
): WorkItemListItem | null {
    const group = items
        .filter(i => i.milestoneId === milestoneId)
        .sort((a, b) => a.sortOrder - b.sortOrder);

    if (workItemId === null) {
        return group.at(-1) ?? null;
    }
    const index = group.findIndex(i => i.id === workItemId);
    return index > 0 ? group[index - 1] : null;
}

/** The first line of a bulk change's result; the skipped items are listed under it one by one. */
export function bulkSummary(result: BulkResult): string {
    return result.updated.length === 0 ? 'Hiçbir görev değişmedi.' : `${result.updated.length} görev güncellendi.`;
}

/**
 * The order of a group after dropping an item before another one (or at the end when beforeId is null). The dragged
 * item may come from another group; it is taken out of its old place first.
 */
export function orderAfterDrop(groupIds: readonly number[], draggedId: number, beforeId: number | null): number[] {
    const ids = groupIds.filter(id => id !== draggedId);
    const index = beforeId === null ? -1 : ids.indexOf(beforeId);
    ids.splice(index === -1 ? ids.length : index, 0, draggedId);
    return ids;
}
