import { Component, DestroyRef, effect, inject, input, output, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Observable, Subscription } from 'rxjs';
import { problemOf } from '../../../core/http/problem-details';
import { REQUEST_TYPE_LABELS } from '../project-labels';
import { RequestTriage, TRIAGE_OUTCOME_LABELS } from './request-triage';
import { RequestTriageService } from './request-triage.service';

/** While the assistant is still reading the request, the card asks again this often, at most MAX_POLLS times. */
const POLL_MS = 6000;
const MAX_POLLS = 20;

/**
 * "Ön değerlendirme" on a request's Genel tab (docs/automations.md → 5): what the assistant said when the request was
 * opened. The assistant changes nothing; a suggested type is saved only with "Uygula". Not shown when there is nothing
 * to say.
 */
@Component({
  selector: 'app-request-triage-card',
  imports: [RouterLink],
  templateUrl: './request-triage-card.component.html',
  styleUrl: './request-triage-card.component.scss',
})
export class RequestTriageCardComponent {
  private readonly _service = inject(RequestTriageService);

  readonly projectId = input.required<number>();
  /** A finished or postponed project keeps its type: the card is read only. */
  readonly readOnly = input(false);
  /** The type was saved on the request, so the page loads it again. */
  readonly typeApplied = output<void>();

  protected readonly outcomeLabels = TRIAGE_OUTCOME_LABELS;
  protected readonly typeLabels = REQUEST_TYPE_LABELS;

  protected readonly triage = signal<RequestTriage | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  private _request?: Subscription;
  private _timer?: ReturnType<typeof setTimeout>;
  private _polls = 0;

  constructor() {
    effect(() => {
      const projectId = this.projectId();
      untracked(() => {
        this._polls = 0;
        this.load(projectId);
      });
    });
    inject(DestroyRef).onDestroy(() => this.stop());
  }

  protected applyType(): void {
    this.act(this._service.applyType(this.projectId()), 'Tür uygulanamadı. Tekrar deneyin.', () => {
      this.triage.set(null);
      this.typeApplied.emit();
    });
  }

  protected dismiss(): void {
    this.act(this._service.dismiss(this.projectId()), 'Kart kapatılamadı. Tekrar deneyin.', () => this.triage.set(null));
  }

  protected retry(): void {
    this.act(this._service.retry(this.projectId()), 'Yeniden denenemedi. Tekrar deneyin.', (triage) => {
      this.triage.set(triage ?? null);
      this._polls = 0;
      this.schedule(this.projectId());
    });
  }

  private act<T>(request: Observable<T>, failure: string, done: (value: T) => void): void {
    this.busy.set(true);
    this.error.set(null);
    request.subscribe({
      next: (value) => {
        this.busy.set(false);
        done(value);
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(problemOf(err)?.detail ?? problemOf(err)?.title ?? failure);
      },
    });
  }

  private load(projectId: number): void {
    this.stop();
    this._request = this._service.get(projectId).subscribe({
      next: (triage) => {
        this.triage.set(triage ?? null);
        if (triage?.status === 'Pending') {
          this.schedule(projectId);
        }
      },
      error: () => this.triage.set(null),
    });
  }

  private schedule(projectId: number): void {
    clearTimeout(this._timer);
    if (this._polls++ < MAX_POLLS) {
      this._timer = setTimeout(() => this.load(projectId), POLL_MS);
    }
  }

  private stop(): void {
    this._request?.unsubscribe();
    clearTimeout(this._timer);
  }
}
