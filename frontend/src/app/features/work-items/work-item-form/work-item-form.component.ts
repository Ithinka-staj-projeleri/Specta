import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { rxResource } from '@angular/core/rxjs-interop';
import { Observable, concat, last, map, of } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { CopyLinkButtonComponent } from '../../../shared/components/copy-link-button/copy-link-button.component';
import { recordLinkFrom } from '../../../shared/models/record-link';
import { UserLookup } from '../../../shared/models/user-summary';
import { LocalDatePipe } from '../../../shared/pipes/local-date-pipe';
import { Label, labelTextColor } from '../models/label';
import {
    Milestone, SaveWorkItem, WORK_ITEM_PRIORITIES, WORK_ITEM_PRIORITY_LABELS, WORK_ITEM_STATUSES,
    WORK_ITEM_STATUS_LABELS, WorkItem, WorkItemListItem, WorkItemPriority, WorkItemStatus,
    previousItemOf,
} from '../models/work-item';
import { AttachmentService } from '../attachment.service';
import { WorkItemService } from '../work-item.service';
import { RequirementService } from '../../requirements/requirement.service';
import { WorkItemAttachmentsComponent } from '../work-item-attachments/work-item-attachments.component';
import { WorkItemHistoryComponent } from '../work-item-history/work-item-history.component';
import { WorkItemLockComponent, WorkItemStatusComponent } from '../work-item-marks.component';
import { AzureDevOpsWorkItemComponent } from '../../integrations/azure-devops-work-item/azure-devops-work-item.component';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';
import { ToastService } from '../../../shared/services/toast.service';

type Field = 'title' | 'description' | 'milestoneId' | 'requirementId' | 'assigneeIds' | 'labelIds' | 'dueDate';

/**
 * A work item in a panel on the right: adds a new one or shows and edits an existing one, with its waiting links.
 * Links are saved at once (they need Proje Yönetimi, karar 7b); the other fields with "Kaydet".
 * Contract: docs/work-items.md → 3, 4.2, 4.3
 */
@Component({
    selector: 'app-work-item-form',
    imports: [
        SkeletonComponent, ReactiveFormsModule, CopyLinkButtonComponent, LocalDatePipe, WorkItemStatusComponent, WorkItemLockComponent,
        WorkItemHistoryComponent, WorkItemAttachmentsComponent, AzureDevOpsWorkItemComponent,
    ],
    templateUrl: './work-item-form.component.html',
    styleUrl: './work-item-form.component.scss',
})
export class WorkItemFormComponent implements OnInit {
    private readonly toast = inject(ToastService);
    private readonly service = inject(WorkItemService);
    private readonly attachmentService = inject(AttachmentService);
    private readonly requirementService = inject(RequirementService);
    private readonly auth = inject(AuthService);
    private readonly router = inject(Router);
    private readonly fb = inject(FormBuilder);

    readonly projectId = input.required<number>();
    /** null adds a new item. */
    readonly workItemId = input<number | null>(null);
    /** The milestone a new item goes to (the group's "+ Görev"). */
    readonly initialMilestoneId = input<number | null>(null);
    /** The requirement a new item is done for. */
    readonly initialRequirementId = input<number | null>(null);
    /** Every item of the project: for the waiting links and "Önceki göreve bağla". */
    readonly items = input<WorkItemListItem[]>([]);
    readonly milestones = input<Milestone[]>([]);
    /** Every label of the company, inactive ones too. */
    readonly labels = input<Label[]>([]);
    readonly users = input<UserLookup[]>([]);
    readonly readOnly = input(false);

    readonly saved = output<WorkItem>();
    /** A link was added or removed; the list's locks may change. */
    readonly linksChanged = output<void>();
    /** A file was added or removed on a saved item; the list's paper clip count may change. */
    readonly attachmentsChanged = output<void>();
    readonly closed = output<void>();

    protected readonly statusLabels = WORK_ITEM_STATUS_LABELS;
    protected readonly priorityLabels = WORK_ITEM_PRIORITY_LABELS;
    protected readonly statuses = WORK_ITEM_STATUSES;
    protected readonly priorities = WORK_ITEM_PRIORITIES;
    protected readonly labelTextColor = labelTextColor;

    /** Karar 21: the "Onay gerekir" flag is set and cleared only with Onay. */
    protected readonly canApprove = computed(() => this.auth.hasPermission('Approval'));
    /** Karar 7b: links are added and removed only with Proje Yönetimi. */
    protected readonly canLink = computed(() => this.auth.hasPermission('ProjectManagement') && !this.readOnly());

    protected readonly form = this.fb.nonNullable.group({
        title: ['', [Validators.required, Validators.maxLength(300)]],
        description: ['', Validators.maxLength(10000)],
        status: this.fb.nonNullable.control<WorkItemStatus>('Backlog'),
        priority: this.fb.nonNullable.control<WorkItemPriority>('None'),
        milestoneId: this.fb.control<number | null>(null),
        requirementId: this.fb.control<number | null>(null),
        dueDate: [''],
        requiresApproval: [false],
        /** New item only: wait for the last item of its milestone (karar 7c). */
        linkToPrevious: [false],
    });

    protected readonly assigneeIds = signal<ReadonlySet<number>>(new Set());
    protected readonly labelIds = signal<ReadonlySet<number>>(new Set());

    /** The item as last loaded; null while adding. */
    protected readonly item = signal<WorkItem | null>(null);
    protected readonly loading = signal(false);
    protected readonly saving = signal(false);
    protected readonly submitted = signal(false);
    protected readonly serverErrors = signal<Record<string, string[]>>({});

    /** The milestone chosen in the form, so "Önceki göreve bağla" follows it. */
    protected readonly chosenMilestone = signal<number | null>(null);

    protected readonly link = computed(() => {
        const id = this.workItemId();
        return id === null ? null : recordLinkFrom(this.router.url, this.projectId(), 'work-items', id);
    });

    /** Active milestones, and the item's own one while it is inactive, so saving does not move the item. */
    protected readonly milestoneOptions = computed(() => {
        const current = this.item()?.milestoneId ?? null;
        return this.milestones().filter(m => m.isActive || m.id === current);
    });

    /** The project's requirements (the API returns at most 100 per page; a project has fewer). */
    private readonly requirements = rxResource({
        params: () => this.projectId(),
        stream: ({ params }) => this.requirementService.list(params, {}, 1, 100).pipe(map(r => r.items)),
    });

    /** Requirements a task can be done for: not cancelled ones, and the item's own one after it was cancelled. */
    protected readonly requirementOptions = computed(() => {
        const current = this.item()?.requirement?.id ?? null;
        return (this.requirements.value() ?? []).filter(r => r.status !== 'Cancelled' || r.id === current);
    });

    /** Active labels, and the item's own inactive ones, which may stay (karar 5). */
    protected readonly labelOptions = computed(() => {
        const own = new Set(this.item()?.labels.map(l => l.id) ?? []);
        return this.labels().filter(l => l.isActive || own.has(l.id));
    });

    /** For a new item: the last item of the chosen milestone. For a saved one: the item before it in its group. */
    protected readonly previous = computed(() => {
        const item = this.item();
        if (item === null) {
            return previousItemOf(this.items(), this.chosenMilestone(), null);
        }
        const previous = previousItemOf(this.items(), item.milestoneId, item.id);
        return previous && !item.waitsFor.some(w => w.id === previous.id) ? previous : null;
    });

    /** Items this one could wait for: the project's others it does not wait for yet. The API checks cycles. */
    protected readonly linkCandidates = computed(() => {
        const item = this.item();
        if (item === null) return [];
        const waited = new Set(item.waitsFor.map(w => w.id));
        return this.items().filter(i => i.id !== item.id && !waited.has(i.id));
    });

    /** Files chosen while adding the item; sent one by one after it is saved (B5). */
    protected readonly pendingFiles = signal<File[]>([]);

    protected readonly linkTarget = signal<number | null>(null);
    /** Bumped after a link change, so the history shows it. */
    protected readonly historyVersion = signal(0);
    protected readonly linking = signal(false);

    ngOnInit(): void {
        this.form.controls.milestoneId.valueChanges.subscribe(id => this.chosenMilestone.set(id));

        const id = this.workItemId();
        if (id === null) {
            this.form.patchValue({ milestoneId: this.initialMilestoneId(), requirementId: this.initialRequirementId() });
            this.applyReadOnly();
            return;
        }
        this.load(id);
    }

    private load(id: number): void {
        this.loading.set(true);
        this.service.get(this.projectId(), id).subscribe({
            next: item => {
                this.fill(item);
                this.loading.set(false);
            },
            error: () => this.closed.emit(),
        });
    }

    private fill(item: WorkItem): void {
        this.item.set(item);
        this.form.patchValue({
            title: item.title,
            description: item.description ?? '',
            status: item.status,
            priority: item.priority,
            milestoneId: item.milestoneId,
            requirementId: item.requirement?.id ?? null,
            dueDate: item.dueDate ?? '',
            requiresApproval: item.requiresApproval,
        });
        this.assigneeIds.set(new Set(item.assignees.map(a => a.id)));
        this.labelIds.set(new Set(item.labels.map(l => l.id)));
        this.applyReadOnly();
    }

    private applyReadOnly(): void {
        if (this.readOnly()) {
            this.form.disable();
            return;
        }
        if (!this.canApprove()) {
            this.form.controls.requiresApproval.disable();
        }
        if (!this.canLink()) {
            this.form.controls.linkToPrevious.disable();
        }
    }

    protected toggle(set: 'assignee' | 'label', id: number): void {
        const target = set === 'assignee' ? this.assigneeIds : this.labelIds;
        target.update(ids => {
            const next = new Set(ids);
            if (!next.delete(id)) next.add(id);
            return next;
        });
    }

    protected errorFor(field: Field): string | null {
        const fromServer = this.serverErrors()[field];
        if (fromServer?.length) {
            return fromServer[0];
        }
        if (!this.submitted()) {
            return null;
        }
        const value = this.form.getRawValue();
        switch (field) {
            case 'title':
                if (!value.title.trim()) return 'Başlık zorunludur.';
                return value.title.length > 300 ? 'Başlık en fazla 300 karakter olabilir.' : null;
            case 'description':
                return value.description.length > 10000 ? 'Açıklama en fazla 10000 karakter olabilir.' : null;
            default:
                return null;
        }
    }

    protected save(): void {
        this.submitted.set(true);
        this.serverErrors.set({});
        if (this.errorFor('title') || this.errorFor('description')) {
            return;
        }

        const value = this.form.getRawValue();
        const id = this.workItemId();
        const body: SaveWorkItem = {
            title: value.title.trim(),
            description: value.description.trim() || null,
            milestoneId: value.milestoneId,
            requirementId: value.requirementId,
            priority: value.priority,
            dueDate: value.dueDate || null,
            assigneeIds: [...this.assigneeIds()],
            labelIds: [...this.labelIds()],
            requiresApproval: value.requiresApproval,
            ...(id === null ? {} : { status: value.status }),
        };

        // Chosen before saving: once saved, the new item is the last one of its group itself.
        const previous = id === null && value.linkToPrevious && this.canLink() ? this.previous() : null;
        const request = id === null
            ? this.service.create(this.projectId(), body)
            : this.service.update(this.projectId(), id, body);

        this.saving.set(true);
        request.subscribe({
            next: item => {
                // The item is saved even if the link or a file is refused; the error interceptor shows why.
                const link: Observable<unknown> = previous === null
                    ? of(null)
                    : this.service.addWaitsFor(this.projectId(), item.id, previous.id);
                const files = this.pendingFiles().map(file =>
                    this.attachmentService.upload(this.projectId(), item.id, file, false));
                concat(link, ...files).pipe(last(null, null)).subscribe({
                    complete: () => this.done(item),
                    error: () => this.done(item),
                });
            },
            error: err => {
                this.saving.set(false);
                this.serverErrors.set(fieldErrorsOf(err));
            },
        });
    }

    private done(item: WorkItem): void {
        this.saving.set(false);
        this.toast.success('Görev kaydedildi.');
        this.saved.emit(item);
        this.closed.emit();
    }

    protected addLink(waitsForId: number | null): void {
        const item = this.item();
        if (item === null || waitsForId === null || this.linking()) {
            return;
        }
        this.linking.set(true);
        this.service.addWaitsFor(this.projectId(), item.id, waitsForId).subscribe({
            next: () => this.afterLinkChange(item.id),
            error: () => this.linking.set(false),
        });
    }

    protected removeLink(waitsForId: number): void {
        const item = this.item();
        if (item === null || this.linking()) {
            return;
        }
        this.linking.set(true);
        this.service.removeWaitsFor(this.projectId(), item.id, waitsForId).subscribe({
            next: () => this.afterLinkChange(item.id),
            error: () => this.linking.set(false),
        });
    }

    /** Reloads only the attachments: what is typed in the form stays. */
    protected onAttachmentsChanged(): void {
        const item = this.item();
        if (item === null) {
            return;
        }
        this.service.get(this.projectId(), item.id).subscribe(fresh => {
            this.item.update(current => current && { ...current, attachments: fresh.attachments, attachmentCount: fresh.attachmentCount });
            this.historyVersion.update(v => v + 1);
            this.attachmentsChanged.emit();
        });
    }

    /** Reloads only the links: what is typed in the form stays. */
    private afterLinkChange(id: number): void {
        this.service.get(this.projectId(), id).subscribe(item => {
            this.item.update(current => current && { ...current, waitsFor: item.waitsFor, waitedBy: item.waitedBy, isBlocked: item.isBlocked });
            this.linkTarget.set(null);
            this.linking.set(false);
            this.historyVersion.update(v => v + 1);
            this.linksChanged.emit();
        });
    }
}
