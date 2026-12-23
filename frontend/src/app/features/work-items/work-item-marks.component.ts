import { Component, computed, input } from '@angular/core';
import { UserSummary } from '../../shared/models/user-summary';
import { labelTextColor } from './models/label';
import {
    LabelSummary, WORK_ITEM_PRIORITY_LABELS, WORK_ITEM_STATUS_CATEGORIES, WORK_ITEM_STATUS_LABELS, WorkItemPriority,
    WorkItemStatus,
} from './models/work-item';

/**
 * Linear-like status circle: dashed (waiting), empty (not started), half (started), full (done), crossed (canceled).
 * The name is in the title for the mouse and in the text for screen readers.
 */
@Component({
    selector: 'app-work-item-status',
    template: `<span class="icon" [class]="category()" [title]="label()"></span><span class="sr-only">{{ label() }}</span>`,
    styles: `
        :host { display: inline-flex; flex: none; }
        .icon { width: 13px; height: 13px; border: 2px solid var(--muted); border-radius: 50%; }
        .waiting { border-style: dashed; }
        .notstarted { border-color: var(--fg); }
        .started { border-color: var(--warn); background: linear-gradient(90deg, var(--warn) 50%, transparent 50%); }
        .completed { border-color: var(--accent); background: var(--accent); }
        .canceled { background: linear-gradient(45deg, transparent 42%, var(--muted) 42%, var(--muted) 58%, transparent 58%); }
        .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    `,
})
export class WorkItemStatusComponent {
    readonly status = input.required<WorkItemStatus>();
    protected readonly category = computed(() => `icon ${WORK_ITEM_STATUS_CATEGORIES[this.status()].toLowerCase()}`);
    protected readonly label = computed(() => WORK_ITEM_STATUS_LABELS[this.status()]);
}

/** Three bars, as many dark as the priority is high; urgent is a red square, none a dash. */
@Component({
    selector: 'app-work-item-priority',
    template: `
        @if (priority() === 'Urgent') {
            <span class="urgent" [title]="label()">!</span>
        } @else {
            <span class="bars" [title]="label()">
                @for (bar of bars; track bar) { <i [class.on]="bar <= level()" [style.height.%]="40 + bar * 20"></i> }
            </span>
        }
        <span class="sr-only">{{ label() }}</span>
    `,
    styles: `
        :host { display: inline-flex; flex: none; }
        .bars { display: inline-flex; align-items: flex-end; gap: 2px; width: 14px; height: 12px; }
        i { width: 3px; background: var(--line); }
        i.on { background: var(--fg); }
        .urgent { width: 13px; height: 13px; border-radius: 3px; background: var(--bad); color: var(--on-solid); font: 700 10px/13px sans-serif; text-align: center; }
        .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    `,
})
export class WorkItemPriorityComponent {
    readonly priority = input.required<WorkItemPriority>();
    protected readonly bars = [1, 2, 3];
    protected readonly level = computed(() => ({ None: 0, Low: 1, Medium: 2, High: 3, Urgent: 3 })[this.priority()]);
    protected readonly label = computed(() => WORK_ITEM_PRIORITY_LABELS[this.priority()]);
}

/** A closed lock: the item waits for items that are not finished yet (karar 7c). */
@Component({
    selector: 'app-work-item-lock',
    template: `
        <svg viewBox="0 0 16 16" width="13" height="13" aria-hidden="true">
            <path fill="currentColor" d="M4 7V5a4 4 0 1 1 8 0v2h1v8H3V7h1zm2 0h4V5a2 2 0 1 0-4 0v2z" />
        </svg>
        <span class="sr-only">Engelli</span>
    `,
    host: { title: 'Önce bitmesi gereken görevler tamamlanmadı' },
    styles: `
        :host { display: inline-flex; flex: none; color: var(--bad); }
        .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
    `,
})
export class WorkItemLockComponent {}

/** A paper clip with the number of the item's attachments (B5); shown only when there is at least one. */
@Component({
    selector: 'app-work-item-attachment-count',
    template: `
        <svg viewBox="0 0 16 16" width="12" height="12" aria-hidden="true">
            <path fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"
                d="M10.5 4.5 5.8 9.2a1.4 1.4 0 0 0 2 2l5-5a2.8 2.8 0 0 0-4-4l-5 5a4.2 4.2 0 0 0 6 6l4.2-4.2" />
        </svg>
        <span>{{ count() }}</span>
    `,
    host: { '[title]': 'count() + " belge"' },
    styles: `:host { display: inline-flex; flex: none; align-items: center; gap: 2px; color: var(--muted); font-size: 12px; }`,
})
export class WorkItemAttachmentCountComponent {
    readonly count = input.required<number>();
}

/** The item's labels as colored chips. */
@Component({
    selector: 'app-work-item-labels',
    template: `
        @for (l of labels(); track l.id) {
            <span [style.background]="l.color" [style.color]="textColor(l.color)">{{ l.name }}</span>
        }
    `,
    styles: `
        :host { display: inline-flex; flex-wrap: wrap; gap: 4px; }
        span { padding: 0 8px; border-radius: 10px; font-size: 12px; line-height: 20px; white-space: nowrap; }
    `,
})
export class WorkItemLabelsComponent {
    readonly labels = input<LabelSummary[]>([]);
    protected readonly textColor = labelTextColor;
}

/** The assignees' initials in overlapping circles; the full name is in the title and for screen readers. */
@Component({
    selector: 'app-work-item-assignees',
    template: `
        @for (a of assignees(); track a.id) {
            <span [title]="a.fullName" [attr.aria-label]="a.fullName">{{ initials(a.fullName) }}</span>
        }
    `,
    styles: `
        :host { display: inline-flex; min-width: 22px; }
        span {
            display: inline-flex; align-items: center; justify-content: center; width: 22px; height: 22px;
            border: 2px solid var(--panel); border-radius: 50%; background: var(--accent-soft); color: var(--accent);
            font-size: 10px; font-weight: 600;
        }
        span + span { margin-left: -6px; }
    `,
})
export class WorkItemAssigneesComponent {
    readonly assignees = input<UserSummary[]>([]);

    protected initials(fullName: string): string {
        return fullName.split(' ').filter(Boolean).map(p => p[0]).slice(0, 2).join('').toLocaleUpperCase('tr');
    }
}
