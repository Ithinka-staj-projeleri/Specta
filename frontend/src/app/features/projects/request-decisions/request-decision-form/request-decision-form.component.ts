import { Component, computed, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RequestDecisionForm } from '../request-decision';

/** What the form is filled in for: it decides the title, the date field and the button. */
export type DecisionFormMode = 'reject' | 'postpone';

/** The filled-in form; reevaluationDate only for a postponement. */
export interface DecisionFormResult {
    decision: RequestDecisionForm;
    reevaluationDate: string | null;
}

/** Today in the user's time zone as "yyyy-MM-dd". */
function today(): string {
    const now = new Date();
    const pad = (n: number) => String(n).padStart(2, '0');
    return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
}

/**
 * Rejecting or postponing a request: the decision date, the reason and, for a postponement, the re-evaluation date.
 * Who decided is the signed-in user, recorded by the API.
 * Rules are checked here first, with the API's messages; the API checks them again.
 */
@Component({
    selector: 'app-request-decision-form',
    imports: [FormsModule],
    templateUrl: './request-decision-form.component.html',
    styleUrl: './request-decision-form.component.scss',
})
export class RequestDecisionFormComponent {
    readonly mode = input.required<DecisionFormMode>();
    readonly busy = input(false);

    readonly submitted = output<DecisionFormResult>();
    readonly cancelled = output<void>();

    protected readonly decisionDate = signal(today());
    protected readonly explanation = signal('');
    protected readonly reevaluationDate = signal('');
    protected readonly tried = signal(false);

    protected readonly title = computed(() =>
        this.mode() === 'postpone' ? 'Talep Erteleme Formu' : 'Talep Ret Formu');

    protected readonly submitLabel = computed(() => {
        switch (this.mode()) {
            case 'postpone': return 'Talebi ertele';
            default: return 'Talebi reddet';
        }
    });

    /** Turkish messages per field, the same texts the API uses; empty when the form is valid. */
    protected readonly errors = computed(() => {
        const errors: Partial<Record<'decisionDate' | 'explanation' | 'reevaluationDate', string>> = {};
        if (!this.decisionDate()) errors.decisionDate = 'Karar tarihi zorunludur.';
        if (!this.explanation().trim()) errors.explanation = 'Gerekçe açıklaması zorunludur.';
        if (this.mode() === 'postpone') {
            if (!this.reevaluationDate()) {
                errors.reevaluationDate = 'Yeniden değerlendirme tarihi zorunludur.';
            } else if (this.decisionDate() && this.reevaluationDate() <= this.decisionDate()) {
                errors.reevaluationDate = 'Yeniden değerlendirme tarihi karar tarihinden sonra olmalıdır.';
            }
        }
        return errors;
    });

    /** Errors appear once the user has tried to send the form. */
    protected readonly shown = computed(() => (this.tried() ? this.errors() : {}));

    protected submit(): void {
        this.tried.set(true);
        if (Object.keys(this.errors()).length > 0) {
            return;
        }

        this.submitted.emit({
            decision: {
                decisionDate: this.decisionDate(),
                explanation: this.explanation().trim(),
            },
            reevaluationDate: this.mode() === 'postpone' ? this.reevaluationDate() : null,
        });
    }
}
