import {
    Milestone, WORK_ITEM_STATUS_CATEGORIES, WORK_ITEM_STATUS_LABELS, WorkItemListItem, groupByMilestone, groupByStatus,
    orderAfterDrop, previousItemOf,
} from './work-item';

// Cross test (PLANNING.md: Dide → Erva's modules, Faz 8 · B4): the Görevler tab's grouping and ordering helpers at their
// edges, against docs/work-items.md → 3.1 (statuses), 3.3 ("Önceki göreve bağla"), 4.1–4.2 (milestones, order).

function item(id: number, milestoneId: number | null, sortOrder: number, status: WorkItemListItem['status'] = 'Backlog'): WorkItemListItem {
    return {
        id, code: `GRV-00${id}`, title: `Görev ${id}`, status, statusCategory: WORK_ITEM_STATUS_CATEGORIES[status],
        priority: 'None', dueDate: null, milestoneId, sortOrder, requiresApproval: false, isBlocked: false, assignees: [],
        labels: [], attachmentCount: 0, requirement: null,
    };
}

function milestone(id: number, isActive = true): Milestone {
    return {
        id, name: `Aşama ${id}`, description: null, targetDate: null, sortOrder: id, isActive,
        counts: { waiting: 0, notStarted: 0, started: 0, completed: 0, canceled: 0 },
    };
}

describe('work item statuses (cross)', () => {
    it('has the seven fixed statuses in Turkish, with Canceled and Duplicate both in the canceled category', () => {
        expect(WORK_ITEM_STATUS_LABELS).toEqual({
            Backlog: 'Bekleyen', Todo: 'Yapılacak', InProgress: 'Devam Ediyor', InReview: 'İncelemede', Done: 'Tamamlandı',
            Canceled: 'İptal Edildi', Duplicate: 'Mükerrer',
        });
        expect(WORK_ITEM_STATUS_CATEGORIES.Canceled).toBe('Canceled');
        expect(WORK_ITEM_STATUS_CATEGORIES.Duplicate).toBe('Canceled');
        expect(WORK_ITEM_STATUS_CATEGORIES.InReview).toBe('Started');
    });
});

describe('groupByStatus (cross)', () => {
    it('gives a board column to every status even with no items, and none takes new items from the column', () => {
        const groups = groupByStatus([]);

        expect(groups.length).toBe(7);
        expect(groups.every(g => g.items.length === 0 && !g.acceptsNew && g.milestoneId === null)).toBe(true);
    });

    it('keeps the API order of the items inside a column', () => {
        const groups = groupByStatus([item(3, null, 1, 'Todo'), item(1, null, 2, 'Todo'), item(2, 5, 1, 'Todo')]);

        expect(groups.find(g => g.status === 'Todo')!.items.map(i => i.id)).toEqual([3, 1, 2]);
    });
});

describe('groupByMilestone (cross)', () => {
    it('always ends with Aşamasız, also when there are no milestones and no items', () => {
        const groups = groupByMilestone([], []);

        expect(groups.map(g => [g.key, g.title, g.acceptsNew])).toEqual([['none', 'Aşamasız', true]]);
    });

    it('keeps an empty active milestone so items can be added to it', () => {
        const groups = groupByMilestone([], [milestone(10)]);

        expect(groups.map(g => g.title)).toEqual(['Aşama 10', 'Aşamasız']);
        expect(groups[0].acceptsNew).toBe(true);
    });

    it('shows an item whose milestone is not in the list under Aşamasız instead of losing it', () => {
        const groups = groupByMilestone([item(1, 99, 1), item(2, 10, 1)], [milestone(10)]);

        expect(groups.map(g => g.items.map(i => i.id))).toEqual([[2], [1]]);
    });

    it('follows the order of the milestones it is given', () => {
        const groups = groupByMilestone([item(1, 10, 1), item(2, 11, 1)], [milestone(11), milestone(10)]);

        expect(groups.map(g => g.milestoneId)).toEqual([11, 10, null]);
    });

    it('lists every item exactly once', () => {
        const items = [item(1, 10, 1), item(2, 11, 1), item(3, null, 1), item(4, 12, 1)];

        const groups = groupByMilestone(items, [milestone(10), milestone(11, false), milestone(12, false)]);

        expect(groups.flatMap(g => g.items.map(i => i.id)).sort()).toEqual([1, 2, 3, 4]);
    });
});

describe('previousItemOf (cross)', () => {
    it('works in the group without a milestone too', () => {
        const items = [item(1, null, 1), item(2, null, 2), item(3, 10, 1)];

        expect(previousItemOf(items, null, 2)?.id).toBe(1);
        expect(previousItemOf(items, null, null)?.id).toBe(2);
    });

    it('goes by the sort order, not by the place in the array', () => {
        const items = [item(1, 10, 3), item(2, 10, 1), item(3, 10, 2)];

        expect(previousItemOf(items, 10, 1)?.id).toBe(3);
        expect(previousItemOf(items, 10, 3)?.id).toBe(2);
    });

    it('is null for the first item, an item of another group and an empty group', () => {
        const items = [item(1, 10, 1), item(2, 11, 1)];

        expect(previousItemOf(items, 10, 1)).toBeNull();
        expect(previousItemOf(items, 10, 2)).toBeNull();
        expect(previousItemOf([], null, null)).toBeNull();
    });

    it('does not change the order of the list it is given', () => {
        const items = [item(1, 10, 2), item(2, 10, 1)];

        previousItemOf(items, 10, 1);

        expect(items.map(i => i.id)).toEqual([1, 2]);
    });
});

describe('orderAfterDrop (cross)', () => {
    it('moves an item down before a later one', () => {
        expect(orderAfterDrop([1, 2, 3, 4], 1, 4)).toEqual([2, 3, 1, 4]);
    });

    it('puts the item at the end when the target is not in the group', () => {
        expect(orderAfterDrop([1, 2, 3], 1, 99)).toEqual([2, 3, 1]);
    });

    it('starts a group when the group was empty', () => {
        expect(orderAfterDrop([], 7, null)).toEqual([7]);
    });

    it('never repeats or loses an item', () => {
        const ids = orderAfterDrop([1, 2, 3], 2, 3);

        expect([...ids].sort()).toEqual([1, 2, 3]);
    });

    it('does not change the list it is given', () => {
        const group = [1, 2, 3];

        orderAfterDrop(group, 3, 1);

        expect(group).toEqual([1, 2, 3]);
    });
});
