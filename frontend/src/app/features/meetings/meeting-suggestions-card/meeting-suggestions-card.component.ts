import { Component, DestroyRef, effect, inject, input, output, signal, untracked } from '@angular/core';
import { Observable, Subscription } from 'rxjs';
import { problemOf } from '../../../core/http/problem-details';
import { DateOnlyPipe } from '../../../shared/pipes/date-only.pipe';
import { OPEN_ISSUE_TYPE_LABELS } from '../../open-issues/models/open-issue';
import { MeetingSuggestions } from './meeting-suggestions';
import { MeetingSuggestionsService } from './meeting-suggestions.service';

/** While the assistant is still reading the minutes, the card asks again this often, at most MAX_POLLS times. */
const POLL_MS = 6000;
const MAX_POLLS = 20;

/**
 * "Asistanın önerileri" on minutes saved without decisions and actions (docs/automations.md → 4.2). The assistant creates
 * nothing: each suggestion becomes an open issue of the minutes only with "Ekle".
 */
@Component({
  selector: 'app-meeting-suggestions-card',
  imports: [DateOnlyPipe],
  templateUrl: './meeting-suggestions-card.component.html',
  styleUrl: './meeting-suggestions-card.component.scss',
})
export class MeetingSuggestionsCardComponent {
  private readonly _service = inject(MeetingSuggestionsService);

  readonly projectId = input.required<number>();
  readonly meetingId = input.required<number>();
  /** The project takes no records: the card is read only. */
  readonly readOnly = input(false);
  /** A suggestion was saved as an open issue, so the minutes load again. */
  readonly added = output<void>();

  protected readonly typeLabels = OPEN_ISSUE_TYPE_LABELS;

  protected readonly card = signal<MeetingSuggestions | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  private _request?: Subscription;
  private _timer?: ReturnType<typeof setTimeout>;
  private _polls = 0;

  constructor() {
    effect(() => {
      const projectId = this.projectId();
      const meetingId = this.meetingId();
      untracked(() => {
        this._polls = 0;
        this.load(projectId, meetingId);
      });
    });
    inject(DestroyRef).onDestroy(() => this.stop());
  }

  protected add(index: number): void {
    this.act(this._service.add(this.projectId(), this.meetingId(), index), 'Öneri eklenemedi. Tekrar deneyin.', (card) => {
      this.card.set(card ?? null);
      this.added.emit();
    });
  }

  protected dismissItem(index: number): void {
    this.act(this._service.dismissItem(this.projectId(), this.meetingId(), index), 'Öneri çıkarılamadı. Tekrar deneyin.',
      (card) => this.card.set(card ?? null));
  }

  protected dismiss(): void {
    this.act(this._service.dismiss(this.projectId(), this.meetingId()), 'Kart kapatılamadı. Tekrar deneyin.',
      () => this.card.set(null));
  }

  protected retry(): void {
    this.act(this._service.retry(this.projectId(), this.meetingId()), 'Yeniden denenemedi. Tekrar deneyin.', (card) => {
      this.card.set(card ?? null);
      this._polls = 0;
      this.schedule();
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

  private load(projectId: number, meetingId: number): void {
    this.stop();
    this._request = this._service.get(projectId, meetingId).subscribe({
      next: (card) => {
        this.card.set(card ?? null);
        if (card?.status === 'Pending') {
          this.schedule();
        }
      },
      error: () => this.card.set(null),
    });
  }

  private schedule(): void {
    clearTimeout(this._timer);
    if (this._polls++ < MAX_POLLS) {
      this._timer = setTimeout(() => this.load(this.projectId(), this.meetingId()), POLL_MS);
    }
  }

  private stop(): void {
    this._request?.unsubscribe();
    clearTimeout(this._timer);
  }
}
