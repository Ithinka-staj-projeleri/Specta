import { DecimalPipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { problemOf } from '../../../core/http/problem-details';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { BadgeTone, StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { LocalDatePipe } from '../../../shared/pipes/local-date-pipe';
import {
  AUTOMATION_KIND_LABELS, AUTOMATION_RESOLUTION_LABELS, AUTOMATION_RUN_STATUS_LABELS, Automation, AutomationKind,
  AutomationRunStatus,
} from '../automation';
import { AutomationService } from '../automation.service';

const PAGE_SIZE = 20;
const STATUS_TONES: Record<AutomationRunStatus, BadgeTone> = { Pending: 'info', Done: 'ok', Failed: 'bad' };

/**
 * "Otomasyonlar" (docs/automations.md → 5): the fixed catalog, each with what it does and never does, the company's
 * switch (only the company administrator changes it), this month's usage and the runs. The suggestions themselves are on
 * the records (request, minutes).
 */
@Component({
  selector: 'app-automations-page',
  imports: [RouterLink, DecimalPipe, LocalDatePipe, StatusBadgeComponent, PaginationComponent, EmptyStateComponent],
  templateUrl: './automations-page.component.html',
  styleUrl: './automations-page.component.scss',
})
export class AutomationsPageComponent {
  private readonly _service = inject(AutomationService);

  protected readonly kindLabels = AUTOMATION_KIND_LABELS;
  protected readonly statusLabels = AUTOMATION_RUN_STATUS_LABELS;
  protected readonly statusTones = STATUS_TONES;
  protected readonly resolutionLabels = AUTOMATION_RESOLUTION_LABELS;
  protected readonly pageSize = PAGE_SIZE;
  protected readonly kinds = Object.keys(AUTOMATION_KIND_LABELS) as AutomationKind[];

  protected readonly list = rxResource({ stream: () => this._service.list() });

  protected readonly kind = signal<AutomationKind | null>(null);
  protected readonly page = signal(1);
  protected readonly runs = rxResource({
    params: () => ({ kind: this.kind(), page: this.page() }),
    stream: ({ params }) => this._service.runs(params.kind, params.page, PAGE_SIZE),
  });

  protected readonly saving = signal<AutomationKind | null>(null);
  protected readonly error = signal<string | null>(null);

  protected toggle(item: Automation, isEnabled: boolean): void {
    this.saving.set(item.kind);
    this.error.set(null);
    this._service.setEnabled(item.kind, isEnabled).subscribe({
      next: (updated) => {
        this.saving.set(null);
        this.list.update((l) => l && { ...l, items: l.items.map((i) => (i.kind === updated.kind ? updated : i)) });
      },
      error: (err) => {
        this.saving.set(null);
        this.error.set(problemOf(err)?.detail ?? problemOf(err)?.title ?? 'Ayar kaydedilemedi. Tekrar deneyin.');
        this.list.reload();
      },
    });
  }

  protected filter(kind: AutomationKind | null): void {
    this.kind.set(kind);
    this.page.set(1);
  }
}
