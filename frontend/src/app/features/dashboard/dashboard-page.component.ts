import { Component, computed, inject, signal } from '@angular/core';
import { rxResource, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { map } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { EmptyStateComponent } from '../../shared/components/empty-state/empty-state.component';
import { StatusBadgeComponent } from '../../shared/components/status-badge/status-badge.component';
import { DateOnlyPipe } from '../../shared/pipes/date-only.pipe';
import { LocalDatePipe } from '../../shared/pipes/local-date-pipe';
import { OPEN_ISSUE_TYPE_LABELS } from '../open-issues/models/open-issue';
import { PROJECT_STATUS_LABELS } from '../../shared/models/project-status';
import { WorkItemService } from '../work-items/work-item.service';
import { ToastService } from '../../shared/services/toast.service';
import { WORK_ITEM_PRIORITY_LABELS, WORK_ITEM_STATUS_LABELS } from '../work-items/models/work-item';
import { REQUIREMENT_PRIORITY_LABELS, REQUIREMENT_PRIORITY_TONES } from '../requirements/models/requirement';
import { RISK_SEVERITY_LABELS, RISK_SEVERITY_TONES, RISK_STATUS_LABELS, severityOf } from '../risks/models/risk';
import { DashboardService } from './dashboard.service';
import { DashboardScope, DashboardWorkItem } from './models/dashboard';
import { FinishButtonComponent } from './finish-button/finish-button.component';
import { TeamWorkloadComponent } from './team-workload/team-workload.component';
import { SkeletonComponent } from '../../shared/components/skeleton/skeleton.component';

/**
 * The dashboard: what waits for the signed-in user and how the projects stand. Contract: docs/dashboard-api.md
 * The scope lives in the URL (?scope=mine), so a refresh or the back button keeps it.
 */
@Component({
  selector: 'app-dashboard-page',
  imports: [SkeletonComponent, FinishButtonComponent, RouterLink, EmptyStateComponent, StatusBadgeComponent, DateOnlyPipe, LocalDatePipe, TeamWorkloadComponent],
  templateUrl: './dashboard-page.component.html',
  styleUrl: './dashboard-page.component.scss',
})
export class DashboardPageComponent {
  private readonly _route = inject(ActivatedRoute);
  private readonly _router = inject(Router);
  private readonly _dashboardService = inject(DashboardService);
  private readonly _auth = inject(AuthService);
  private readonly _workItemService = inject(WorkItemService);
  private readonly _toast = inject(ToastService);

  protected readonly issueTypeLabels = OPEN_ISSUE_TYPE_LABELS;
  protected readonly statusLabels = PROJECT_STATUS_LABELS;
  protected readonly workItemStatusLabels = WORK_ITEM_STATUS_LABELS;
  protected readonly priorityLabels = WORK_ITEM_PRIORITY_LABELS;
  // Labels and colors of the Risks tab, so the dashboard reads the same.
  protected readonly riskStatusLabels = RISK_STATUS_LABELS;
  protected readonly requirementPriorityLabels = REQUIREMENT_PRIORITY_LABELS;
  protected readonly requirementPriorityTones = REQUIREMENT_PRIORITY_TONES;
  protected readonly severityLabels = RISK_SEVERITY_LABELS;
  protected readonly severityTones = RISK_SEVERITY_TONES;
  protected readonly severityOf = severityOf;

  protected readonly scope = toSignal(
    this._route.queryParamMap.pipe(
      map((params) => (params.get('scope') === 'mine' ? 'Mine' : 'All') as DashboardScope)),
    { initialValue: 'All' as DashboardScope },
  );

  protected readonly dashboard = rxResource({
    params: () => this.scope(),
    stream: ({ params }) => this._dashboardService.get(params),
  });

  /** "Elif" from "Elif Yılmaz". */
  protected readonly firstName = computed(() => this._auth.user()?.fullName.split(' ')[0] ?? '');

  /** The longest bar is full width; the others are scaled to it. */
  protected readonly maxStatusCount = computed(() =>
    this.dashboard.hasValue() ? Math.max(1, ...this.dashboard.value().statuses.map((s) => s.count)) : 1);

  protected readonly finishedTotal = computed(() => {
    if (!this.dashboard.hasValue()) {
      return 0;
    }
    const f = this.dashboard.value().summary.finishedThisYear;
    return f.closed + f.rejected;
  });

  /** The tasks being finished now; their tick waits for the answer. */
  protected readonly finishing = signal<ReadonlySet<number>>(new Set());

  /** "Bana atanan görevler": finishes the task without opening it. The API may refuse (approval, waiting for others). */
  protected finish(item: DashboardWorkItem): void {
    this.setFinishing(item.id, true);
    this._workItemService.bulk(item.project.id, { workItemIds: [item.id], status: 'Done' }).subscribe({
      next: result => {
        this.setFinishing(item.id, false);
        if (result.skipped.length > 0) {
          this._toast.error(`${item.code}: ${result.skipped[0].reason}`);
          return;
        }
        this._toast.success(`${item.code} tamamlandı.`);
        this.dashboard.reload();
      },
      error: () => this.setFinishing(item.id, false),
    });
  }

  private setFinishing(id: number, on: boolean): void {
    this.finishing.update(set => {
      const next = new Set(set);
      if (on) next.add(id); else next.delete(id);
      return next;
    });
  }

  protected setScope(scope: DashboardScope): void {
    this._router.navigate([], {
      relativeTo: this._route,
      queryParams: { scope: scope === 'Mine' ? 'mine' : null },
      queryParamsHandling: 'merge',
    });
  }
}
