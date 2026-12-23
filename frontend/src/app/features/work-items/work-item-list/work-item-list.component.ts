import { Component, HostListener, computed, effect, inject, input, output, signal, untracked } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { catchError, map, of } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { DateOnlyPipe } from '../../../shared/pipes/date-only.pipe';
import { LookupService } from '../../../shared/services/lookup.service';
import { ToastService } from '../../../shared/services/toast.service';
import { LabelService } from '../label.service';
import {
    BulkResult, WORK_ITEM_STATUS_LABELS, WorkItemFilter, WorkItemGroup, WorkItemListItem, bulkSummary, groupByMilestone, groupByStatus, orderAfterDrop,
} from '../models/work-item';
import { MilestoneManagerComponent } from '../milestone-manager/milestone-manager.component';
import { WorkItemChange, WorkItemMenuComponent } from '../work-item-menu/work-item-menu.component';
import { WorkItemBoardComponent } from '../work-item-board/work-item-board.component';
import { SaveAsTemplateComponent } from '../save-as-template/save-as-template.component';
import { WorkItemFormComponent } from '../work-item-form/work-item-form.component';
import { WorkItemService } from '../work-item.service';
import { RequirementService } from '../../requirements/requirement.service';
import { AzureDevOpsBadgeComponent } from '../../integrations/azure-devops-work-item/azure-devops-badge.component';
import { AzureDevOpsProjectStore } from '../../integrations/azure-devops-project.store';
import {
    WorkItemAssigneesComponent, WorkItemAttachmentCountComponent, WorkItemLabelsComponent, WorkItemLockComponent,
    WorkItemPriorityComponent, WorkItemStatusComponent,
} from '../work-item-marks.component';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';

type View = 'list' | 'board';
type GroupBy = 'status' | 'milestone';

/** The right-click menu: where it opens and which items it changes. */
interface Menu {
    x: number;
    y: number;
    ids: number[];
}

/**
 * The project's "Görevler" tab (Faz 8 · B4): a list grouped by status or milestone, and a board by status.
 * A right click opens the change menu for the item, or for every selected item when it is one of them; the change goes
 * through the bulk endpoint, which returns the items it could not change with the reason (karar 7d).
 * Contract: docs/work-items.md
 */
@Component({
    selector: 'app-work-item-list',
    imports: [
        SkeletonComponent, FormsModule, EmptyStateComponent, DateOnlyPipe, WorkItemFormComponent, MilestoneManagerComponent,
        WorkItemStatusComponent, WorkItemPriorityComponent, WorkItemLockComponent, WorkItemMenuComponent,
        WorkItemAttachmentCountComponent, WorkItemLabelsComponent, WorkItemAssigneesComponent, WorkItemBoardComponent, SaveAsTemplateComponent,
        AzureDevOpsBadgeComponent,
    ],
    templateUrl: './work-item-list.component.html',
    styleUrl: './work-item-list.component.scss',
})
export class WorkItemListComponent {
    private readonly toast = inject(ToastService);
    private readonly service = inject(WorkItemService);
    private readonly auth = inject(AuthService);
    /** Azure DevOps state of the project's tasks; only on the project page (docs/azure-devops.md → 10). */
    private readonly azure = inject(AzureDevOpsProjectStore, { optional: true });

    readonly projectId = input.required<number>();
    /** True when the project takes no records: items can be read but not changed. */
    readonly readOnly = input(false);
    /** The item to open: ?id= in the address (docs/record-links.md). */
    readonly openId = input<number | null>(null);
    readonly recordClosed = output<void>();

    constructor() {
        effect(() => {
            const id = this.openId();
            if (id !== null) untracked(() => this.editing.set(id));
        });
    }

    protected readonly statusLabels = WORK_ITEM_STATUS_LABELS;

    /** Adding and ordering milestones needs Proje Yönetimi (karar 20); the menu is not shown to others. */
    protected readonly canManage = computed(() => this.auth.hasPermission('ProjectManagement'));
    /** "Şablon olarak kaydet" is for the company administrator, who manages templates (Faz 8 · B7). */
    protected readonly isTenantAdmin = this.auth.isTenantAdmin;
    protected readonly savingAsTemplate = signal(false);
    /** The template just saved from this project, named in a note. */
    protected readonly savedTemplate = signal<string | null>(null);

    protected readonly view = signal<View>('list');
    protected readonly groupBy = signal<GroupBy>('status');

    protected readonly milestoneFilter = signal<number | ''>('');
    protected readonly labelFilter = signal<number | ''>('');
    protected readonly assigneeFilter = signal<number | ''>('');
    protected readonly search = signal('');
    /** What is typed in the search box; it is applied with Enter or when the box loses focus. */
    protected searchText = '';

    protected readonly filter = computed<WorkItemFilter>(() => ({
        milestoneId: this.milestoneFilter() === '' ? undefined : Number(this.milestoneFilter()),
        labelId: this.labelFilter() === '' ? undefined : Number(this.labelFilter()),
        assigneeId: this.assigneeFilter() === '' ? undefined : Number(this.assigneeFilter()),
        q: this.search() || undefined,
    }));

    protected readonly hasFilter = computed(() => Object.values(this.filter()).some(v => v !== undefined));

    protected readonly items = rxResource({
        params: () => ({ projectId: this.projectId(), filter: this.filter() }),
        stream: ({ params }) => this.service.listAll(params.projectId, params.filter),
    });

    /** Every item of the project, without the filters: the form needs it for waiting links. */
    protected readonly allItems = rxResource({
        params: () => this.projectId(),
        stream: ({ params }) => this.service.listAll(params, {}),
    });

    protected readonly milestones = rxResource({
        params: () => this.projectId(),
        stream: ({ params }) => this.service.milestones(params),
    });

    private readonly requirementService = inject(RequirementService);
    /** Requirements the menu can link items to: the project's ones that are not cancelled (at most 100). */
    protected readonly requirements = rxResource({
        params: () => this.projectId(),
        stream: ({ params }) => this.requirementService.list(params, {}, 1, 100)
            .pipe(map(r => r.items.filter(x => x.status !== 'Cancelled'))),
    });

    private readonly labelService = inject(LabelService);
    protected readonly labels = rxResource({ stream: () => this.labelService.list() });

    // A failed load leaves the list empty; the error interceptor has already told the user.
    protected readonly users = toSignal(inject(LookupService).users$.pipe(catchError(() => of([]))), { initialValue: [] });

    protected readonly milestoneList = computed(() => (this.milestones.hasValue() ? this.milestones.value() : []));
    protected readonly activeMilestones = computed(() => this.milestoneList().filter(m => m.isActive));
    protected readonly labelList = computed(() => (this.labels.hasValue() ? this.labels.value() : []));
    protected readonly activeLabels = computed(() => this.labelList().filter(l => l.isActive));
    protected readonly itemList = computed(() => (this.items.hasValue() ? this.items.value() : []));

    protected readonly groups = computed<WorkItemGroup[]>(() =>
        this.view() === 'board' || this.groupBy() === 'status'
            ? groupByStatus(this.itemList())
            : groupByMilestone(this.itemList(), this.milestoneList()));

    /** Groups folded by the person; the canceled statuses start folded, like Linear. */
    protected readonly folded = signal<ReadonlySet<string>>(new Set(['Canceled', 'Duplicate']));

    protected readonly selected = signal<ReadonlySet<number>>(new Set());

    protected readonly menu = signal<Menu | null>(null);

    /** The result of the last change, with the items it could not change. */
    protected readonly result = signal<BulkResult | null>(null);
    protected readonly bulkSummary = bulkSummary;

    /** null: no form; 'new': adding; a number: that item. */
    protected readonly editing = signal<'new' | number | null>(null);
    /** Where a new item goes when added from a group's "+". */
    protected readonly newInMilestone = signal<number | null>(null);
    protected readonly managingMilestones = signal(false);

    /** The item being dragged. */
    private dragged: number | null = null;

    protected milestoneName(id: number | null): string {
        return id === null ? '' : this.milestoneList().find(m => m.id === id)?.name ?? '';
    }

    protected applySearch(): void {
        this.search.set(this.searchText.trim());
    }

    protected clearFilters(): void {
        this.milestoneFilter.set('');
        this.labelFilter.set('');
        this.assigneeFilter.set('');
        this.searchText = '';
        this.search.set('');
    }

    protected toggleFold(key: string): void {
        this.folded.update(set => {
            const next = new Set(set);
            if (!next.delete(key)) next.add(key);
            return next;
        });
    }

    protected toggleSelected(id: number): void {
        this.selected.update(set => {
            const next = new Set(set);
            if (!next.delete(id)) next.add(id);
            return next;
        });
    }

    protected clearSelection(): void {
        this.selected.set(new Set());
    }

    // --- Adding and opening ---

    protected openNew(milestoneId: number | null = null): void {
        this.newInMilestone.set(milestoneId);
        this.editing.set('new');
    }

    protected closeForm(): void {
        this.editing.set(null);
        this.recordClosed.emit();
    }

    /** After the form saved or a link changed: the counts and the locks may have changed too. */
    protected reload(): void {
        this.azure?.reload();
        this.items.reload();
        this.allItems.reload();
        this.milestones.reload();
    }

    // --- The right-click menu ---

    protected openMenu(event: MouseEvent, item: WorkItemListItem): void {
        if (this.readOnly()) {
            return;
        }
        event.preventDefault();
        event.stopPropagation();
        const selected = this.selected();
        const ids = selected.has(item.id) ? [...selected] : [item.id];
        // Kept inside the window: the menu and its submenu are about 440px wide and up to 360px high.
        this.menu.set({
            x: Math.min(event.clientX, window.innerWidth - 460),
            y: Math.min(event.clientY, window.innerHeight - 380),
            ids,
        });
    }

    @HostListener('document:click')
    @HostListener('document:keydown.escape')
    protected closeMenu(): void {
        this.menu.set(null);
    }

    /** The items the menu changes, as listed now. */
    protected readonly menuItems = computed(() => {
        const ids = this.menu()?.ids ?? [];
        return this.itemList().filter(i => ids.includes(i.id));
    });

    protected applyToMenu(change: WorkItemChange): void {
        const ids = this.menu()?.ids ?? [];
        this.closeMenu();
        this.apply(ids, change);
    }

    /** The selection bar uses the same menu, opened under its button. */
    protected openSelectionMenu(event: MouseEvent): void {
        event.stopPropagation();
        const button = (event.currentTarget as HTMLElement).getBoundingClientRect();
        this.menu.set({ x: Math.min(button.left, window.innerWidth - 460), y: button.bottom + 4, ids: [...this.selected()] });
    }

    protected apply(ids: number[], change: WorkItemChange): void {
        if (ids.length === 0) {
            return;
        }
        this.service.bulk(this.projectId(), { workItemIds: ids, ...change }).subscribe(result => {
            // Everything changed: a short message is enough. The panel stays for the items that did not, with their reasons.
            const refused = result.skipped.length > 0;
            this.result.set(refused ? result : null);
            if (!refused) {
                this.toast.success(bulkSummary(result));
            }
            this.reload();
        });
    }

    // --- Dragging: to another column on the board, or to a new place in the milestone list ---

    protected canDrag(): boolean {
        return !this.readOnly() && (this.view() === 'board' || this.groupBy() === 'milestone');
    }

    protected onDragStart(event: DragEvent, item: WorkItemListItem): void {
        this.dragged = item.id;
        event.dataTransfer?.setData('text/plain', item.code);
        if (event.dataTransfer) event.dataTransfer.effectAllowed = 'move';
    }

    protected onDragOver(event: DragEvent): void {
        if (this.dragged !== null) event.preventDefault();
    }

    /** On the board: the column's status. In the milestone list: before the item it is dropped on, or at the end. */
    protected onDrop(event: DragEvent, group: WorkItemGroup, beforeId: number | null = null): void {
        event.preventDefault();
        event.stopPropagation();
        const dragged = this.dragged;
        this.dragged = null;
        if (dragged === null) {
            return;
        }

        if (group.status !== null) {
            const item = this.itemList().find(i => i.id === dragged);
            if (item && item.status !== group.status) {
                this.apply([dragged], { status: group.status });
            }
            return;
        }

        if (beforeId === dragged) {
            return;
        }
        const ids = orderAfterDrop(group.items.map(i => i.id), dragged, beforeId);
        this.service.reorder(this.projectId(), group.milestoneId, ids).subscribe(() => this.reload());
    }
}
