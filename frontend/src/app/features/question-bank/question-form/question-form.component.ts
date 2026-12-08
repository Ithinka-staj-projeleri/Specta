import { Component, computed, effect, input, output, signal, untracked } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { REQUIREMENT_LABELS, Subcategory } from '../../../shared/question-bank/question-bank.models';
import { REQUEST_SOURCE_LABELS } from '../../projects/project-labels';
import { QuestionEdit, RISK_SET, SaveQuestion, cleanQuestion, questionErrors, toSaveQuestion } from '../models/question-set-edit';

/**
 * The dialog of one question of a set (Faz 8 · B6-2): a new one (question null) or an existing one. Checks what it can
 * before saving; the page sends the request and passes the API's field errors back in serverErrors.
 */
@Component({
  selector: 'app-question-form',
  imports: [FormsModule],
  templateUrl: './question-form.component.html',
  styleUrl: './question-form.component.scss',
})
export class QuestionFormComponent {
  readonly question = input<QuestionEdit | null>(null);
  readonly setCode = input.required<string>();
  readonly saving = input(false);
  readonly serverErrors = input<Record<string, string[]>>({});

  readonly saved = output<SaveQuestion>();
  readonly cancelled = output<void>();

  protected readonly subcategories = Object.entries(REQUEST_SOURCE_LABELS) as [Subcategory, string][];
  protected readonly requirementLabels = REQUIREMENT_LABELS;
  protected readonly isRisk = computed(() => this.setCode() === RISK_SET);

  protected form: SaveQuestion = toSaveQuestion(null);
  private readonly localErrors = signal<Record<string, string[]>>({});

  constructor() {
    // A new question (or another one) starts the form again.
    effect(() => {
      const question = this.question();
      untracked(() => {
        this.form = toSaveQuestion(question);
        this.localErrors.set({});
      });
    });
    // The API's errors replace the ones found here.
    effect(() => {
      const errors = this.serverErrors();
      untracked(() => this.localErrors.set(errors));
    });
  }

  protected errorFor(field: string): string | null {
    return this.localErrors()[field]?.[0] ?? null;
  }

  protected submit(): void {
    const body = cleanQuestion(this.form, this.setCode());
    const errors = questionErrors(body);
    this.localErrors.set(errors);
    if (Object.keys(errors).length === 0) {
      this.saved.emit(body);
    }
  }
}
