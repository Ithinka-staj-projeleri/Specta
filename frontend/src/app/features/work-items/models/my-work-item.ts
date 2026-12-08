import { ProjectStatus } from '../../../shared/models/project-status';
import { BadgeTone } from '../../../shared/components/status-badge/status-badge.component';
import { WorkItemPriority, WorkItemStatus, WorkItemStatusCategory } from './work-item';

/** A row of "Görevlerim" (GET /api/v1/my-work-items). Contract: docs/work-items.md → 4.2a */
export interface MyWorkItem {
    project: { id: number; code: string; name: string; status: ProjectStatus };
    id: number;
    code: string;
    title: string;
    status: WorkItemStatus;
    statusCategory: WorkItemStatusCategory;
    priority: WorkItemPriority;
    dueDate: string | null;
    isOverdue: boolean;
    isBlocked: boolean;
    requiresApproval: boolean;
    milestoneName: string | null;
}

export interface MyWorkItemFilter {
    status?: WorkItemStatus[];
    overdue?: boolean;
    includeFinished?: boolean;
    q?: string;
    page: number;
    pageSize: number;
}

/** The badge color of a status category, the same on every list. */
export const WORK_ITEM_CATEGORY_TONES: Record<WorkItemStatusCategory, BadgeTone> = {
    Waiting: 'neutral',
    NotStarted: 'neutral',
    Started: 'info',
    Completed: 'ok',
    Canceled: 'neutral',
};

/** Where the item opens: its project's Görevler tab with the item's panel. */
export function myWorkItemLink(item: MyWorkItem): { path: (string | number)[]; query: Record<string, string | number> } {
    return {
        path: ['/projects', item.project.id],
        query: { tab: 'work-items', id: item.id },
    };
}
