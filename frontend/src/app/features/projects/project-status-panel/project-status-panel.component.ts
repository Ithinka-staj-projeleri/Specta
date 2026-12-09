import { Component, computed, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { problemOf } from '../../../core/http/problem-details';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { PERMISSION_LABELS } from '../../../shared/models/permission';
import {
  OPEN_PROJECT_STATUSES,
  PROJECT_STATUSES,
  ProjectStatus,
  isDecisionStatus,
  permissionForStatusChange,
  takesRecords,
} from '../../../shared/models/project-status';
import { PROJECT_STATUS_LABELS, PROJECT_STATUS_TONES } from '../project-labels';
import { Project } from '../project.model';

/** What the panel needs: a project or a process improvement proposal (both are project records). */
export interface StatusTarget {
  id: number;
  status: ProjectStatus;
}
import { ProjectService } from '../project.service';
import {
  DecisionFormMode,
  DecisionFormResult,
  RequestDecisionFormComponent,
} from '../request-decisions/request-decision-form/request-decision-form.component';
import { RequestDecisionListComponent } from '../request-decisions/request-decision-list/request-decision-list.component';

/** What each status means, under the badge. */
const STATUS_HINTS: Record<ProjectStatus, string> = {
  UnderReview: 'Talep değerlendiriliyor; henüz karar verilmedi.',
  Planned: 'Talep kabul edildi, işe başlanmadı.',
  Postponed: 'Talep ertelendi; geri alınana kadar kayıt almaz.',
  Active: 'Proje devam ediyor.',
  Closed: 'Proje tamamlandı; kayıtlar yalnızca okunur.',
  Rejected: 'Talep reddedildi; geri alınana kadar kayıt almaz.',
  Lost: 'Proje kaybedildi; kayıtlar yalnızca okunur.',
  Redirected: 'Talep başka bir yere yönlendirildi; kayıtlar yalnızca okunur.',
};

/**
 * The project's status on the Genel Bilgiler tab (Faz 8, kararlar 17–17b; docs/work-items.md → 3.4, 4.7): change it,
 * reject or postpone with the rejection / postponement decision, take a postponed or rejected project back, and the filled-in
 * forms. The screen disables what the user's permissions do not allow; the API decides.
 */
@Component({
  selector: 'app-project-status-panel',
  imports: [StatusBadgeComponent, RequestDecisionFormComponent, RequestDecisionListComponent],
  templateUrl: './project-status-panel.component.html',
  styleUrl: './project-status-panel.component.scss',
})
export class ProjectStatusPanelComponent {
  private readonly _projectService = inject(ProjectService);
  private readonly _auth = inject(AuthService);

  readonly project = input.required<StatusTarget>();
  /** The project after a change, so the page shows the new status everywhere. */
  readonly changed = output<Project>();

  protected readonly statusLabels = PROJECT_STATUS_LABELS;
  protected readonly statusTones = PROJECT_STATUS_TONES;
  protected readonly hints = STATUS_HINTS;
  protected readonly openStatuses = OPEN_PROJECT_STATUSES;

  protected readonly status = computed(() => this.project().status);
  protected readonly onHold = computed(() => isDecisionStatus(this.status()));
  protected readonly canDecide = computed(() => takesRecords(this.status()));

  /** The status menu: every status but the current one and the two set by the form. */
  protected readonly targets = computed(() =>
    PROJECT_STATUSES.filter((s) => s !== this.status() && !isDecisionStatus(s)).map((s) => ({
      status: s,
      missing: this.missingPermission(this.status(), s),
    })),
  );

  protected readonly target = signal<ProjectStatus | ''>('');
  protected readonly resumeTo = signal<ProjectStatus>('UnderReview');
  protected readonly formMode = signal<DecisionFormMode | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  /** Reject, postpone and take back need Onay; the buttons say so instead of disappearing (karar 2b). */
  protected readonly approvalMissing = computed(() =>
    this._auth.hasPermission('Approval') ? null : `«${PERMISSION_LABELS.Approval}» yetkisi gerekir.`);

  protected readonly decisions = rxResource({
    params: () => ({ projectId: this.project().id, status: this.status() }),
    stream: ({ params }) => this._projectService.requestDecisions(params.projectId),
  });

  protected readonly decisionRows = computed(() => (this.decisions.hasValue() ? this.decisions.value() : []));

  protected targetMissing(): string | null {
    const target = this.target();
    return target ? this.missingPermission(this.status(), target) : null;
  }

  protected changeStatus(): void {
    const target = this.target();
    if (target) {
      this.run(this._projectService.changeStatus(this.project().id, target));
    }
  }

  protected openForm(mode: DecisionFormMode): void {
    this.error.set(null);
    this.formMode.set(mode);
  }

  protected submitDecision(result: DecisionFormResult): void {
    const id = this.project().id;
    this.run(
      this.formMode() === 'postpone'
        ? this._projectService.postpone(id, result.decision, result.reevaluationDate!)
        : this._projectService.reject(id, result.decision),
    );
  }

  protected resume(): void {
    this.run(this._projectService.resume(this.project().id, this.resumeTo()));
  }

  private run(request: Observable<Project>): void {
    this.busy.set(true);
    this.error.set(null);
    request.subscribe({
      next: (project) => {
        this.busy.set(false);
        this.formMode.set(null);
        this.target.set('');
        this.changed.emit(project);
      },
      error: (err) => {
        this.busy.set(false);
        this.error.set(problemOf(err)?.detail ?? problemOf(err)?.title ?? 'Durum değiştirilemedi. Tekrar deneyin.');
        // Permissions are not in the token: a 403 may mean they changed, so read them again.
        this._auth.refreshMe();
      },
    });
  }

  private missingPermission(from: ProjectStatus, to: ProjectStatus): string | null {
    const needed = permissionForStatusChange(from, to);
    return needed && !this._auth.hasPermission(needed) ? `«${PERMISSION_LABELS[needed]}» yetkisi gerekir.` : null;
  }
}
