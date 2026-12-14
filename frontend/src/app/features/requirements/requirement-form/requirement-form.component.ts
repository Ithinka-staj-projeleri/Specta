import { Component, computed, inject, input, OnInit, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Router, RouterLink } from '@angular/router';
import { CopyLinkButtonComponent } from '../../../shared/components/copy-link-button/copy-link-button.component';
import { projectRecordLink, recordLinkFrom } from '../../../shared/models/record-link';
import { FormBuilder, ReactiveFormsModule } from '@angular/forms';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import {
  REQUIREMENT_PRIORITY_LABELS, Requirement, RequirementPriority, SaveRequirement,
} from '../models/requirement';
import { RequirementTypeService } from '../requirement-type.service';
import { RequirementService } from '../requirement.service';
import { WorkItemLink } from '../../work-items/models/work-item';
import { WorkItemStatusComponent } from '../../work-items/work-item-marks.component';
import { WorkItemService } from '../../work-items/work-item.service';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';
import { ToastService } from '../../../shared/services/toast.service';

type Field = 'typeId' | 'priority' | 'title' | 'description' | 'acceptanceCriteria';

const MAX_LENGTHS = { title: 300, description: 4000, acceptanceCriteria: 4000 } as const;

/**
 * Add or edit a requirement. A new one starts as a draft; the status is changed from the list. A saved one also shows
 * its work items with how many are done, and adds a new one by its title (Azure DevOps: the Tasks under a User Story).
 */
@Component({
  selector: 'app-requirement-form',
  imports: [SkeletonComponent, ReactiveFormsModule, CopyLinkButtonComponent, RouterLink, WorkItemStatusComponent],
  templateUrl: './requirement-form.component.html',
  styleUrl: './requirement-form.component.scss',
})
export class RequirementFormComponent implements OnInit {
  private readonly toast = inject(ToastService);
  private readonly _requirementService = inject(RequirementService);
  private readonly _fb = inject(FormBuilder);

  readonly projectId = input.required<number>();
  /** null adds a new record. */
  readonly requirementId = input<number | null>(null);

  private readonly _router = inject(Router);

  /** "Bağlantıyı kopyala" (Faz 5 · F8): only for a saved record. */
  protected readonly link = computed(() => {
    const id = this.requirementId();
    return id === null ? null : recordLinkFrom(this._router.url, this.projectId(), 'requirements', id);
  });

  readonly saved = output<Requirement>();
  readonly cancelled = output<void>();
  /** A work item was added under the requirement; the list's progress changes. */
  readonly workItemsChanged = output<void>();

  private readonly _workItemService = inject(WorkItemService);

  /** The work items done for the requirement and how many of them are done (canceled and duplicate ones do not count). */
  protected readonly workItems = signal<WorkItemLink[]>([]);
  protected readonly progress = signal({ total: 0, done: 0 });
  protected readonly newWorkItemTitle = signal('');
  protected readonly addingWorkItem = signal(false);
  protected readonly workItemError = signal<string | null>(null);

  protected workItemLink(workItemId: number) {
    return projectRecordLink(this.projectId(), 'work-items', workItemId);
  }

  protected readonly priorityLabels = REQUIREMENT_PRIORITY_LABELS;
  protected readonly priorities = Object.keys(REQUIREMENT_PRIORITY_LABELS) as RequirementPriority[];
  protected readonly maxLengths = MAX_LENGTHS;

  protected readonly form = this._fb.nonNullable.group({
    typeId: this._fb.control<number | null>(null),
    priority: this._fb.nonNullable.control<RequirementPriority>('ShouldHave'),
    title: [''],
    description: [''],
    acceptanceCriteria: [''],
  });

  private readonly _typeService = inject(RequirementTypeService);
  private readonly _allTypes = rxResource({ stream: () => this._typeService.list() });
  /** The type the record had when it was opened: it stays selectable after being made inactive. */
  private readonly _savedTypeId = signal<number | null>(null);

  /** The company's active types, plus the record's own type if it was made inactive later. */
  protected readonly types = computed(() =>
    (this._allTypes.value() ?? []).filter(t => t.isActive || t.id === this._savedTypeId()));

  /** The record's code while editing ("GR-003"). */
  protected readonly code = signal<string | null>(null);
  protected readonly loading = signal(false);
  protected readonly saving = signal(false);
  protected readonly submitted = signal(false);
  /** Messages from the API, by field name. */
  protected readonly serverErrors = signal<Record<string, string[]>>({});

  ngOnInit(): void {
    const id = this.requirementId();
    if (id === null) {
      return;
    }

    this.loading.set(true);
    this._requirementService.get(this.projectId(), id).subscribe({
      next: (requirement) => {
        this.code.set(requirement.code);
        this._savedTypeId.set(requirement.typeId);
        this.workItems.set(requirement.workItems);
        this.progress.set(requirement.progress);
        this.form.setValue({
          typeId: requirement.typeId,
          priority: requirement.priority,
          title: requirement.title,
          description: requirement.description ?? '',
          acceptanceCriteria: requirement.acceptanceCriteria ?? '',
        });
        this.loading.set(false);
      },
      // The error interceptor has already told the user.
      error: () => this.cancelled.emit(),
    });
  }

  /** A new work item under the requirement, in Backlog; its other fields are filled in on the work item's own form. */
  protected addWorkItem(): void {
    const id = this.requirementId();
    const title = this.newWorkItemTitle().trim();
    if (id === null || !title || this.addingWorkItem()) {
      return;
    }

    this.addingWorkItem.set(true);
    this.workItemError.set(null);
    this._workItemService.create(this.projectId(), {
      title, description: null, milestoneId: null, requirementId: id, priority: 'None', dueDate: null,
      assigneeIds: [], labelIds: [], requiresApproval: false,
    }).subscribe({
      next: () => this._requirementService.get(this.projectId(), id).subscribe(requirement => {
        this.workItems.set(requirement.workItems);
        this.progress.set(requirement.progress);
        this.newWorkItemTitle.set('');
        this.addingWorkItem.set(false);
        this.workItemsChanged.emit();
      }),
      error: (err) => {
        this.addingWorkItem.set(false);
        this.workItemError.set(fieldErrorsOf(err)['title']?.[0] ?? null);
      },
    });
  }

  /** The first message for a field: the API's first, then the form's own check after the first save. */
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
        return value.title.length > MAX_LENGTHS.title ? 'Başlık en fazla 300 karakter olabilir.' : null;
      case 'description':
        return value.description.length > MAX_LENGTHS.description ? 'Açıklama en fazla 4000 karakter olabilir.' : null;
      case 'acceptanceCriteria':
        return value.acceptanceCriteria.length > MAX_LENGTHS.acceptanceCriteria
          ? 'Kabul ölçütleri en fazla 4000 karakter olabilir.'
          : null;
      default:
        return null;
    }
  }

  protected save(): void {
    this.submitted.set(true);
    this.serverErrors.set({});
    if (this.errorFor('title') || this.errorFor('description') || this.errorFor('acceptanceCriteria')) {
      return;
    }

    const value = this.form.getRawValue();
    const body: SaveRequirement = {
      typeId: value.typeId,
      priority: value.priority,
      title: value.title.trim(),
      description: value.description.trim() || null,
      acceptanceCriteria: value.acceptanceCriteria.trim() || null,
    };

    const id = this.requirementId();
    const request = id === null
      ? this._requirementService.create(this.projectId(), body)
      : this._requirementService.update(this.projectId(), id, body);

    this.saving.set(true);
    request.subscribe({
      next: (requirement) => {
        this.saving.set(false);
        this.toast.success('Gereksinim kaydedildi.');
        this.saved.emit(requirement);
      },
      error: (err) => {
        this.saving.set(false);
        this.serverErrors.set(fieldErrorsOf(err));
      },
    });
  }
}
