import { Component, inject } from '@angular/core';
import { ToastService } from '../../services/toast.service';

/** Shows the messages of ToastService in the corner, over dialogs too. Once, in the app root. */
@Component({
  selector: 'app-toast-host',
  template: `
    <div aria-live="polite">
      @for (toast of service.toasts(); track toast.id) {
        <div class="toast" [class.bad]="toast.tone === 'bad'" [attr.role]="toast.tone === 'bad' ? 'alert' : null">
          <svg viewBox="0 0 24 24" aria-hidden="true"><path [attr.d]="toast.tone === 'bad' ? 'M12 7v6M12 16.500v.01' : 'M7 12.500l3.500 3.500L17 9'" /></svg>
          <span>{{ toast.message }}</span>
          <button type="button" aria-label="Mesajı kapat" (click)="service.dismiss(toast.id)">×</button>
        </div>
      }
    </div>
  `,
  styles: `
    :host { position: fixed; right: 20px; bottom: 20px; z-index: 200; width: min(380px, calc(100vw - 40px)); pointer-events: none; }
    .toast {
      display: flex; align-items: flex-start; gap: 10px; margin-top: 8px; padding: 12px 14px; border: 1px solid var(--line-strong);
      border-radius: 10px; background: var(--hover); box-shadow: 0 10px 30px var(--shadow); pointer-events: auto;
      animation: rise .2s ease-out;
    }
    svg {
      flex: none; width: 22px; height: 22px; border-radius: 50%; background: var(--ok-soft); fill: none; stroke: var(--ok);
      stroke-width: 2.2; stroke-linecap: round; stroke-linejoin: round;
    }
    .bad svg { background: var(--bad-soft); stroke: var(--bad); }
    span { flex: 1; min-width: 0; overflow-wrap: anywhere; white-space: pre-line; }
    button { padding: 0 4px; border: 0; background: none; color: var(--muted); font-size: 18px; line-height: 1.2; cursor: pointer; }
    button:hover { color: var(--fg); }
  `,
})
export class ToastHostComponent {
  protected readonly service = inject(ToastService);
}
