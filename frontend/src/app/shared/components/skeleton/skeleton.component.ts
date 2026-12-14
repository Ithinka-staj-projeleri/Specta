import { Component, computed, input } from '@angular/core';

/** Gray lines in the place of a list or form while it loads; screen readers hear "Yükleniyor…". */
@Component({
  selector: 'app-skeleton',
  template: `
    <span class="sr-only" role="status">Yükleniyor…</span>
    @for (width of widths(); track $index) {
      <div class="line" aria-hidden="true"><i></i><i [style.width.%]="width"></i></div>
    }
  `,
  styles: `
    :host { display: block; padding: 8px 0; }
    .line { display: flex; align-items: center; gap: 14px; padding: 13px 4px; }
    i { height: 12px; border-radius: 6px; background: var(--line); animation: pulse 1.4s ease-in-out infinite; }
    i:first-child { flex: none; width: 64px; }
    .sr-only { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }
    @keyframes pulse { 50% { opacity: .4; } }
  `,
})
export class SkeletonComponent {
  readonly rows = input(5);
  protected readonly widths = computed(() => Array.from({ length: this.rows() }, (_, i) => [62, 44, 70, 52, 38][i % 5]));
}
