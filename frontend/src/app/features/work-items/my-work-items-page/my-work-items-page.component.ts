import { Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { DateOnlyPipe } from '../../../shared/pipes/date-only.pipe';
import { MyWorkItem, MyWorkItemFilter, WORK_ITEM_CATEGORY_TONES, myWorkItemLink } from '../models/my-work-item';
import { WORK_ITEM_PRIORITY_LABELS, WORK_ITEM_STATUS_LABELS } from '../models/work-item';
import { WorkItemService } from '../work-item.service';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';

const PAGE_SIZE = 20;

type Show = 'open' | 'overdue' | 'notStarted' | 'started' | 'done' | 'all';

/** What each choice of "Göster" asks the API for. */
const SHOW_FILTERS: Record<Show, Omit<MyWorkItemFilter, 'page' | 'pageSize' | 'q'>> = {
    open: {},
    overdue: { overdue: true },
    notStarted: { status: ['Backlog', 'Todo'] },
    started: { status: ['InProgress', 'InReview'] },
    done: { includeFinished: true, status: ['Done'] },
    all: { includeFinished: true },
};

/**
 * Menu → Görevlerim: the signed-in user's work items in every project, overdue first. A row opens the item on its
 * project's Görevler tab. Contract: docs/work-items.md → 4.2a. The choice is kept in the URL (?show=overdue).
 */
@Component({
    selector: 'app-my-work-items-page',
    imports: [SkeletonComponent, RouterLink, EmptyStateComponent, PaginationComponent, StatusBadgeComponent, DateOnlyPipe],
    templateUrl: './my-work-items-page.component.html',
    styleUrl: './my-work-items-page.component.scss',
})
export class MyWorkItemsPageComponent {
    private readonly service = inject(WorkItemService);
    private readonly router = inject(Router);
    private readonly route = inject(ActivatedRoute);

    protected readonly statusLabels = WORK_ITEM_STATUS_LABELS;
    protected readonly priorityLabels = WORK_ITEM_PRIORITY_LABELS;
    protected readonly categoryTones = WORK_ITEM_CATEGORY_TONES;
    protected readonly pageSize = PAGE_SIZE;
    protected readonly linkOf = myWorkItemLink;

    protected readonly showOptions: { value: Show; label: string }[] = [
        { value: 'open', label: 'Açık görevlerim' },
        { value: 'overdue', label: 'Gecikenler' },
        { value: 'notStarted', label: 'Başlanmamışlar' },
        { value: 'started', label: 'Devam edenler' },
        { value: 'done', label: 'Tamamlananlar' },
        { value: 'all', label: 'Tümü (bitenler dahil)' },
    ];

    protected readonly show = signal<Show>(this.initialShow());
    protected readonly q = signal('');
    protected readonly page = signal(1);
    private searchTimer: ReturnType<typeof setTimeout> | undefined;

    protected readonly items = rxResource({
        params: () => ({ show: this.show(), q: this.q(), page: this.page() }),
        stream: ({ params }) => this.service.mine({
            ...SHOW_FILTERS[params.show], q: params.q, page: params.page, pageSize: PAGE_SIZE,
        }),
    });

    protected onShowChange(value: Show): void {
        this.show.set(value);
        this.page.set(1);
        this.router.navigate([], { relativeTo: this.route, queryParams: { show: value === 'open' ? null : value } });
    }

    /** Waits until typing stops, so each letter does not send a request. */
    protected onSearch(text: string): void {
        clearTimeout(this.searchTimer);
        this.searchTimer = setTimeout(() => {
            this.q.set(text);
            this.page.set(1);
        }, 300);
    }

    protected open(item: MyWorkItem): void {
        const link = myWorkItemLink(item);
        this.router.navigate(link.path, { queryParams: link.query });
    }

    protected emptyMessage(): string {
        if (this.q().trim()) return 'Aramaya uyan görev yok.';
        switch (this.show()) {
            case 'open': return 'Size atanmış açık görev yok.';
            case 'overdue': return 'Geciken göreviniz yok.';
            default: return 'Bu filtreye uyan görev yok.';
        }
    }

    private initialShow(): Show {
        const value = this.route.snapshot.queryParamMap.get('show') as Show | null;
        return value && value in SHOW_FILTERS ? value : 'open';
    }
}
