import { Component, input, output, signal } from '@angular/core';
import { DateOnlyPipe } from '../../../shared/pipes/date-only.pipe';
import { WORK_ITEM_STATUS_LABELS, WorkItemGroup, WorkItemListItem, WorkItemStatus, nextStatus } from '../models/work-item';
import {
    WorkItemAssigneesComponent, WorkItemAttachmentCountComponent, WorkItemLabelsComponent, WorkItemLockComponent,
    WorkItemPriorityComponent, WorkItemStatusComponent,
} from '../work-item-marks.component';

/**
 * The board view: one column per status. Dragging a card to another column changes its status; the list component
 * sends the change, so the board and the list share the menu, the selection and the bulk result.
 */
@Component({
    selector: 'app-work-item-board',
    imports: [
        DateOnlyPipe, WorkItemStatusComponent, WorkItemPriorityComponent, WorkItemLockComponent, WorkItemLabelsComponent,
        WorkItemAssigneesComponent, WorkItemAttachmentCountComponent,
    ],
    templateUrl: './work-item-board.component.html',
    styleUrl: './work-item-board.component.scss',
})
export class WorkItemBoardComponent {
    /** The status groups, every status in order. */
    readonly groups = input.required<WorkItemGroup[]>();
    readonly selected = input<ReadonlySet<number>>(new Set());
    readonly draggable = input(false);

    readonly open = output<number>();
    readonly menu = output<{ event: MouseEvent; item: WorkItemListItem }>();
    readonly dragStarted = output<{ event: DragEvent; item: WorkItemListItem }>();
    readonly dropped = output<{ event: DragEvent; group: WorkItemGroup }>();
    readonly moved = output<{ item: WorkItemListItem; status: WorkItemStatus }>();

    protected readonly statusLabels = WORK_ITEM_STATUS_LABELS;
    protected readonly nextStatus = nextStatus;

    /** The column a card is held over. */
    protected readonly over = signal<string | null>(null);

    /** Moving onto a card inside the column also fires dragleave: only leaving the column counts. */
    protected leave(event: DragEvent): void {
        if (!(event.currentTarget as HTMLElement).contains(event.relatedTarget as Node | null)) {
            this.over.set(null);
        }
    }
}
