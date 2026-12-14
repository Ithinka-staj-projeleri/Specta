import { Injectable, signal } from '@angular/core';

export type ToastTone = 'ok' | 'bad';

export interface Toast {
  id: number;
  tone: ToastTone;
  message: string;
}

/** An error stays longer: it has to be read, a confirmation only noticed. */
const DURATION: Record<ToastTone, number> = { ok: 3500, bad: 9000 };

/** Short messages over the page ("Risk kaydedildi."); shown by ToastHostComponent. */
@Injectable({ providedIn: 'root' })
export class ToastService {
  private nextId = 1;
  private readonly _toasts = signal<Toast[]>([]);
  readonly toasts = this._toasts.asReadonly();

  success(message: string): void {
    this.show('ok', message);
  }

  error(message: string): void {
    this.show('bad', message);
  }

  dismiss(id: number): void {
    this._toasts.update(list => list.filter(t => t.id !== id));
  }

  private show(tone: ToastTone, message: string): void {
    // Several requests of one page can fail with the same message: it is said once.
    if (this._toasts().some(t => t.tone === tone && t.message === message)) {
      return;
    }
    const id = this.nextId++;
    this._toasts.update(list => [...list, { id, tone, message }]);
    setTimeout(() => this.dismiss(id), DURATION[tone]);
  }
}
