import { labelTextColor } from './label';
import {
    Milestone, WORK_ITEM_STATUSES, WorkItemListItem, bulkSummary, groupByMilestone, groupByStatus, nextStatus, orderAfterDrop,
    previousItemOf,
} from './work-item';

function item(id: number, milestoneId: number | null, sortOrder: number, status: WorkItemListItem['status'] = 'Backlog'): WorkItemListItem {
    return {
        id, code: `GRV-00${id}`, title: `Görev ${id}`, status, statusCategory: 'Waiting', priority: 'None', dueDate: null,
        milestoneId, sortOrder, requiresApproval: false, isBlocked: false, assignees: [], labels: [], attachmentCount: 0, requirement: null,
    };
}

function milestone(id: number, isActive = true): Milestone {
    return {
        id, name: `Aşama ${id}`, description: null, targetDate: null, sortOrder: id, isActive,
        counts: { waiting: 0, notStarted: 0, started: 0, completed: 0, canceled: 0 },
    };
}

describe('work item groups', () => {
    it('groupByStatus keeps every status in order, empty ones too', () => {
        const groups = groupByStatus([item(1, null, 1, 'Done'), item(2, null, 2, 'Todo')]);

        expect(groups.map(g => g.status)).toEqual([...WORK_ITEM_STATUSES]);
        expect(groups.find(g => g.status === 'Done')!.items.map(i => i.id)).toEqual([1]);
        expect(groups.find(g => g.status === 'Backlog')!.items).toEqual([]);
    });

    it('groupByMilestone lists milestones, then the items without one; an empty inactive milestone is left out', () => {
        const groups = groupByMilestone(
            [item(1, 10, 1), item(2, null, 1), item(3, 11, 1)],
            [milestone(10), milestone(11, false), milestone(12, false)]);

        expect(groups.map(g => g.title)).toEqual(['Aşama 10', 'Aşama 11 (pasif)', 'Aşamasız']);
        expect(groups.map(g => g.acceptsNew)).toEqual([true, false, true]);
        expect(groups[2].items.map(i => i.id)).toEqual([2]);
    });
});

describe('previousItemOf', () => {
    const items = [item(1, 10, 2), item(2, 10, 1), item(3, null, 1), item(4, 10, 3)];

    it('for a new item is the last item of the milestone', () => {
        expect(previousItemOf(items, 10, null)?.id).toBe(4);
        expect(previousItemOf(items, 99, null)).toBeNull();
    });

    it('for a saved item is the one just before it in its milestone', () => {
        expect(previousItemOf(items, 10, 1)?.id).toBe(2);
        expect(previousItemOf(items, 10, 2)).toBeNull();
    });
});

describe('orderAfterDrop', () => {
    it('puts the item before the one it is dropped on', () => {
        expect(orderAfterDrop([1, 2, 3], 3, 1)).toEqual([3, 1, 2]);
    });

    it('puts the item at the end when dropped on the group, also when it comes from another group', () => {
        expect(orderAfterDrop([1, 2], 1, null)).toEqual([2, 1]);
        expect(orderAfterDrop([1, 2], 7, 2)).toEqual([1, 7, 2]);
    });
});

describe('nextStatus', () => {
    it('goes one step towards Tamamlandı and stops there', () => {
        expect(nextStatus('Backlog')).toBe('Todo');
        expect(nextStatus('InReview')).toBe('Done');
        expect(nextStatus('Done')).toBeNull();
        expect(nextStatus('Canceled')).toBeNull();
    });
});

describe('bulkSummary', () => {
    it('counts the items that changed', () => {
        expect(bulkSummary({ updated: ['GRV-001', 'GRV-002'], skipped: [] })).toBe('2 görev güncellendi.');
        expect(bulkSummary({ updated: [], skipped: [{ code: 'GRV-003', reason: 'x' }] })).toBe('Hiçbir görev değişmedi.');
    });
});

describe('labelTextColor', () => {
    it('is dark on a light label and white on a dark one', () => {
        expect(labelTextColor('#F5F5F5')).toBe('#18242b');
        expect(labelTextColor('#2F63A8')).toBe('#fff');
    });
});
