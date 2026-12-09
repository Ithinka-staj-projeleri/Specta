import { Component, computed, input, output, signal } from '@angular/core';
import { UserLookup } from '../../../shared/models/user-summary';
import { Label } from '../models/label';
import { RequirementListItem } from '../../requirements/models/requirement';
import {
    BulkWorkItems, Milestone, WORK_ITEM_PRIORITIES, WORK_ITEM_PRIORITY_LABELS, WORK_ITEM_STATUSES,
    WORK_ITEM_STATUS_LABELS, WorkItemListItem,
} from '../models/work-item';
import { WorkItemPriorityComponent, WorkItemStatusComponent } from '../work-item-marks.component';

type Submenu = 'status' | 'priority' | 'assignee' | 'dueDate' | 'label' | 'milestone' | 'requirement';

/** The change a menu choice asks for; the list sends it to the bulk endpoint with the items' ids. */
export type WorkItemChange = Omit<BulkWorkItems, 'workItemIds'>;

/**
 * The right-click menu of the work item list (Linear-like): Durum, Öncelik, Sorumlu, Termin, Etiketler, Aşama, Gereksinim.
 * A person or label is ticked when every item the menu changes has it; choosing it again takes it off all of them.
 */
@Component({
    selector: 'app-work-item-menu',
    imports: [WorkItemStatusComponent, WorkItemPriorityComponent],
    templateUrl: './work-item-menu.component.html',
    styleUrl: './work-item-menu.component.scss',
    // Clicks inside the menu must not reach the document, which closes it.
    host: { '(click)': '$event.stopPropagation()', '(contextmenu)': '$event.preventDefault()' },
})
export class WorkItemMenuComponent {
    readonly x = input.required<number>();
    readonly y = input.required<number>();
    /** The items the menu changes. */
    readonly items = input.required<WorkItemListItem[]>();
    readonly users = input<UserLookup[]>([]);
    /** Active labels and milestones: inactive ones cannot be given. */
    readonly labels = input<Label[]>([]);
    readonly milestones = input<Milestone[]>([]);
    /** The project's requirements that are not cancelled. */
    readonly requirements = input<RequirementListItem[]>([]);

    readonly change = output<WorkItemChange>();

    protected readonly statuses = WORK_ITEM_STATUSES;
    protected readonly statusLabels = WORK_ITEM_STATUS_LABELS;
    protected readonly priorities = WORK_ITEM_PRIORITIES;
    protected readonly priorityLabels = WORK_ITEM_PRIORITY_LABELS;

    protected readonly submenu = signal<Submenu | null>(null);

    protected readonly title = computed(() => `${this.items().length} görev`);

    protected allHaveAssignee(userId: number): boolean {
        const items = this.items();
        return items.length > 0 && items.every(i => i.assignees.some(a => a.id === userId));
    }

    protected allHaveLabel(labelId: number): boolean {
        const items = this.items();
        return items.length > 0 && items.every(i => i.labels.some(l => l.id === labelId));
    }

    protected toggleAssignee(userId: number): void {
        this.change.emit(this.allHaveAssignee(userId) ? { removeAssigneeIds: [userId] } : { addAssigneeIds: [userId] });
    }

    protected toggleLabel(labelId: number): void {
        this.change.emit(this.allHaveLabel(labelId) ? { removeLabelIds: [labelId] } : { addLabelIds: [labelId] });
    }

    protected setDueDate(value: string): void {
        this.change.emit(value ? { dueDate: value } : { clearDueDate: true });
    }
}
