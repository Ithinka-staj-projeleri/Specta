import { Component, computed, inject, linkedSignal, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { Observable } from 'rxjs';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { REQUIREMENT_LABELS } from '../../../shared/question-bank/question-bank.models';
import { REQUEST_SOURCE_LABELS } from '../../projects/project-labels';
import {
  BandEdit, MEANING_LABELS, QuestionEdit, QuestionSetEdit, SaveQuestion, SharedOptionEdit, moveId,
  rangesAreContiguous,
} from '../models/question-set-edit';
import { QuestionFormComponent } from '../question-form/question-form.component';
import { QuestionSetEditService } from '../question-set-edit.service';

/**
 * /admin/question-sets (company administrator): the company's five question sets (Faz 8 · B6-10, step 4). Questions are
 * added, edited, ordered and deactivated, never deleted; shared option labels and band ranges change, their meanings do
 * not. Contract: docs/question-bank-api.md → B6
 */
@Component({
  selector: 'app-question-set-admin-page',
  imports: [FormsModule, EmptyStateComponent, StatusBadgeComponent, QuestionFormComponent],
  templateUrl: './question-set-admin-page.component.html',
  styleUrl: './question-set-admin-page.component.scss',
})
export class QuestionSetAdminPageComponent {
  private readonly service = inject(QuestionSetEditService);

  protected readonly sets = rxResource({ stream: () => this.service.listSets() });
  /** The chosen set; the first one until the administrator picks another. */
  protected readonly setCode = linkedSignal(() => this.sets.value()?.[0]?.code ?? null);
  protected readonly view = rxResource({
    params: () => this.setCode() ?? undefined,
    stream: ({ params }) => this.service.get(params),
  });

  protected readonly subcategoryLabels = REQUEST_SOURCE_LABELS;
  protected readonly requirementLabels = REQUIREMENT_LABELS;
  protected readonly meaningLabels = MEANING_LABELS;

  protected readonly activeCount = computed(() => this.view.value()?.questions.filter(q => q.isActive).length ?? 0);

  /** Editable copies of the shared options and bands; reset whenever the view changes. */
  protected readonly sharedOptions = linkedSignal<SharedOptionEdit[]>(() =>
    (this.view.value()?.sharedOptions ?? []).map(o => ({ ...o })));
  protected readonly bands = linkedSignal<BandEdit[]>(() =>
    (this.view.value()?.bands ?? []).map(b => ({ ...b, ranges: b.ranges.map(r => ({ ...r })) })));

  protected readonly busy = signal(false);
  protected readonly setErrors = signal<Record<string, string[]>>({});

  /** undefined: no form; null: a new question. */
  protected readonly editing = signal<QuestionEdit | null | undefined>(undefined);
  protected readonly errors = signal<Record<string, string[]>>({});

  protected choose(code: string): void {
    if (code !== this.setCode()) {
      this.setCode.set(code);
      this.editing.set(undefined);
      this.setErrors.set({});
    }
  }

  // ---- Questions ----

  protected edit(question: QuestionEdit | null): void {
    this.errors.set({});
    this.editing.set(question);
  }

  protected saveQuestion(body: SaveQuestion): void {
    const target = this.editing();
    const code = this.setCode();
    if (target === undefined || !code) return;

    const request = target === null
      ? this.service.addQuestion(code, body)
      : this.service.updateQuestion(code, target.id, body);
    this.run(request, () => this.editing.set(undefined), errors => this.errors.set(errors));
  }

  protected move(question: QuestionEdit, delta: -1 | 1): void {
    const view = this.view.value();
    if (!view) return;
    const ids = view.questions.map(q => q.id);
    const moved = moveId(ids, question.id, delta);
    if (moved !== ids) {
      this.run(this.service.reorder(view.set.code, moved));
    }
  }

  // ---- Shared options and bands ----

  protected saveSharedOptions(): void {
    const code = this.setCode();
    if (!code) return;
    if (this.sharedOptions().some(o => !o.label.trim())) {
      this.setErrors.set({ sharedOptions: ['Seçenek adı zorunludur.'] });
      return;
    }
    this.setErrors.set({});
    const sharedOptions = this.sharedOptions().map(o => ({ id: o.id, label: o.label.trim(), requiresNote: o.requiresNote }));
    this.run(this.service.updateSet(code, { sharedOptions }), undefined, errors => this.setErrors.set(errors));
  }

  protected saveBands(): void {
    const code = this.setCode();
    if (!code) return;
    if (!this.bands().every(b => rangesAreContiguous(b.ranges))) {
      this.setErrors.set({ bands: ['Aralıklar boşluksuz ve çakışmasız olmalıdır.'] });
      return;
    }
    this.setErrors.set({});
    const bands = this.bands().map(b => ({ section: b.section, ranges: b.ranges.map(r => ({ min: r.min, max: r.max })) }));
    this.run(this.service.updateSet(code, { bands }), undefined, errors => this.setErrors.set(errors));
  }

  /** Every write returns the whole view; it replaces the one on screen. A 409 or other error comes as an alert. */
  private run(request: Observable<QuestionSetEdit>, done?: () => void, fieldErrors?: (errors: Record<string, string[]>) => void): void {
    this.busy.set(true);
    request.subscribe({
      next: view => {
        this.busy.set(false);
        this.view.set(view);
        done?.();
      },
      error: err => {
        this.busy.set(false);
        fieldErrors?.(fieldErrorsOf(err));
      },
    });
  }
}
