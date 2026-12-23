import { Component, input, output } from '@angular/core';

/** The round tick before a task: finishes it without opening it. */
@Component({
  selector: 'app-finish-button',
  template: `
    <button type="button" title="Tamamlandı olarak işaretle" [disabled]="busy()"
      [attr.aria-label]="name() + ': tamamlandı olarak işaretle'" (click)="finish.emit()">
      <svg viewBox="0 0 24 24" aria-hidden="true"><path d="M6 12.500l4 4L18 8" /></svg>
    </button>
  `,
  styles: `
    :host { display: flex; flex: none; }
    button { width: 22px; height: 22px; padding: 2px; border: 1.5px solid var(--line-strong); border-radius: 50%; background: none; color: transparent; cursor: pointer; }
    button:hover, button:focus-visible, button:disabled { border-color: var(--accent); color: var(--accent); }
    svg { display: block; fill: none; stroke: currentColor; stroke-width: 3; stroke-linecap: round; stroke-linejoin: round; }
  `,
})
export class FinishButtonComponent {
  /** The task's code and title, for screen readers. */
  readonly name = input.required<string>();
  readonly busy = input(false);
  readonly finish = output<void>();
}
