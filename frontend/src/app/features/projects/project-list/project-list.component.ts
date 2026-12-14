import { DatePipe } from '@angular/common';
import { Component, computed, inject, linkedSignal } from '@angular/core';
import { rxResource, takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Params, Router, RouterLink } from '@angular/router';
import { debounceTime, distinctUntilChanged, map, Subject } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { PROJECT_STATUSES } from '../../../shared/models/project-status';
import {
  PROJECT_PRIORITY_LABELS,
  PROJECT_PRIORITY_TONES,
  PROJECT_STATUS_LABELS,
  PROJECT_STATUS_TONES,
  assigneeNames,
} from '../project-labels';
import { PagedResult } from '../../../shared/models/paged-result';
import { ProjectFilter, ProjectListItem, ProjectStatus } from '../project.model';
import { ProjectService } from '../project.service';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';

/**
 * Faz 8 (karar 17c): requests and projects are one list. The tabs are Talepler (Değerlendirmede), Aktif (Planlandı and
 * Devam Ediyor) and Tümü; the "Durum" choice narrows it to one status.
 */
type ProjectTab = 'requests' | 'active' | 'all';
type ProjectView = ProjectTab | ProjectStatus;

const TAB_STATUSES: Record<Exclude<ProjectTab, 'all'>, ProjectStatus[]> = {
  requests: ['UnderReview'],
  active: ['Planned', 'Active'],
};

const PAGE_SIZE = 20;

/**
 * The project list. Filters live in the URL (?view=Closed&search=portal&page=2),
 * so a refresh, a shared link or the back button shows the same list.
 */
@Component({
  selector: 'app-project-list',
  imports: [SkeletonComponent, DatePipe, RouterLink, EmptyStateComponent, PaginationComponent, StatusBadgeComponent],
  templateUrl: './project-list.component.html',
  styleUrl: './project-list.component.scss',
})
export class ProjectListComponent {
  private readonly _route = inject(ActivatedRoute);
  private readonly _router = inject(Router);
  private readonly _projectService = inject(ProjectService);
  private readonly _auth = inject(AuthService);

  readonly statusLabels = PROJECT_STATUS_LABELS;
  readonly statusTones = PROJECT_STATUS_TONES;
  readonly priorityLabels = PROJECT_PRIORITY_LABELS;
  readonly priorityTones = PROJECT_PRIORITY_TONES;
  readonly names = assigneeNames;
  readonly pageSize = PAGE_SIZE;

  readonly tabs: { value: ProjectTab; label: string }[] = [
    { value: 'requests', label: 'Talepler' },
    { value: 'active', label: 'Aktif' },
    { value: 'all', label: 'Tümü' },
  ];

  readonly statusOptions = PROJECT_STATUSES;

  private readonly _query = toSignal(this._route.queryParamMap, { requireSync: true });

  /**
   * The button is shown to everyone (karar 2b): without "Talep Açma" the request page explains what is missing and
   * whom to ask, instead of the button disappearing without a reason.
   */
  readonly canOpenRequest = computed(() => !!this._auth.user());

  readonly emptyMessage = computed(() => (this.view() === 'requests' ? 'Değerlendirmede talep yok.' : 'Bu filtreye uyan proje yok.'));

  readonly view = computed(() => (this._query().get('view') as ProjectView | null) ?? 'active');
  /** The highlighted tab; a single status is shown under Tümü. */
  readonly tab = computed<ProjectTab>(() => {
    const view = this.view();
    return view === 'requests' || view === 'active' ? view : 'all';
  });
  /** The status chosen in the "Durum" list, or '' for the whole tab. */
  readonly statusChoice = computed(() => (this.tabs.some((t) => t.value === this.view()) ? '' : this.view()));
  readonly search = computed(() => this._query().get('search') ?? '');
  readonly personId = computed(() => this._query().get('person') ?? '');
  readonly page = computed(() => Number(this._query().get('page')) || 1);

  /** URL → API filter. */
  readonly filter = computed<ProjectFilter>(() => {
    const filter: ProjectFilter = {
      search: this.search() || undefined,
      personId: this.personId() ? Number(this.personId()) : undefined,
      page: this.page(),
      pageSize: PAGE_SIZE,
    };

    const view = this.view();
    if (view === 'all') {
      return filter;
    }
    return { ...filter, status: view === 'requests' || view === 'active' ? TAB_STATUSES[view] : [view] };
  });

  /** Reloads whenever the filter changes; a newer request cancels the older one. */
  readonly projects = rxResource({
    params: () => this.filter(),
    stream: ({ params }) => this._projectService.list(params),
  });

  /** Every active user: the "Tüm kişiler" filter lists the projects a person works on. */
  private readonly _people = rxResource({
    stream: () => this._projectService.users(),
  });

  // A resource throws when its value is read in the error state (e.g. the API is down),
  // which would stop the whole screen from updating. Read it only when there is a value.
  readonly personOptions = computed(() => (this._people.hasValue() ? this._people.value() : []));

  /** The last loaded page. Kept while the next one loads, so the table fades instead of disappearing. */
  private readonly _lastResult = linkedSignal<PagedResult<ProjectListItem> | undefined, PagedResult<ProjectListItem> | undefined>({
    source: () => (this.projects.hasValue() ? this.projects.value() : undefined),
    computation: (current, previous) => current ?? previous?.value,
  });

  readonly rows = computed(() => this._lastResult()?.items ?? []);
  readonly totalCount = computed(() => this._lastResult()?.totalCount ?? 0);

  /** Search runs 300 ms after typing stops, not on every key. */
  private readonly _searchInput = new Subject<string>();

  constructor() {
    this._searchInput
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed())
      .subscribe((text) => this.setFilter({ search: text.trim() || null }));
  }

  onSearchInput(text: string): void {
    this._searchInput.next(text);
  }

  onViewChange(view: string): void {
    this.setFilter({ view: view === 'active' ? null : view });
  }

  /** "Tüm durumlar" goes back to the Tümü tab. */
  onStatusChange(status: string): void {
    this.onViewChange(status || 'all');
  }

  /** "3 / 5 görev": completed among those not canceled; nothing when the project has no work items. */
  progressText(project: ProjectListItem): string | null {
    return project.workItems.total > 0 ? `${project.workItems.completed} / ${project.workItems.total}` : null;
  }

  progressPercent(project: ProjectListItem): number {
    return project.workItems.total > 0 ? Math.round((project.workItems.completed / project.workItems.total) * 100) : 0;
  }

  onPersonChange(personId: string): void {
    this.setFilter({ person: personId || null });
  }

  openProject(projectId: number): void {
    this._router.navigate(['/projects', projectId]);
  }

  onPageChange(page: number): void {
    this._router.navigate([], {
      relativeTo: this._route,
      queryParams: { page: page === 1 ? null : page },
      queryParamsHandling: 'merge',
    });
  }

  /** Changing a filter starts again from page 1. Null removes the parameter from the URL. */
  private setFilter(changes: Params): void {
    this._router.navigate([], {
      relativeTo: this._route,
      queryParams: { ...changes, page: null },
      queryParamsHandling: 'merge',
    });
  }
}
