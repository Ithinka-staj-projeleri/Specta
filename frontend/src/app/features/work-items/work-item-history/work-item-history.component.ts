import { Component, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { LocalDatePipe } from '../../../shared/pipes/local-date-pipe';
import { AuditService } from '../../audit/audit.service';
import { HistoryLine, historyLine } from '../models/work-item-history';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';

/** The newest changes are enough in a panel; the project's "Kayıt Geçmişi" tab has them all. */
const PAGE_SIZE = 50;

/**
 * "Değişiklik geçmişi" in the work item's panel: its own changes and its assignees, labels and waiting links, newest
 * first (docs/work-items.md → 8). Reloads when `version` changes, after a save or a link change.
 */
@Component({
    selector: 'app-work-item-history',
    imports: [SkeletonComponent, LocalDatePipe],
    template: `
        <h4>Değişiklik geçmişi</h4>
        @if (history.error()) {
            <p class="muted">Geçmiş yüklenemedi.</p>
        } @else if (history.hasValue()) {
            @for (line of lines(); track line.id) {
                <div class="line">
                    <span class="meta">{{ line.who }} · {{ line.when | localDate }}</span>
                    <span>{{ line.text }}</span>
                    @for (c of line.changes; track c.field) {
                        <span class="change">{{ c.field }}: {{ c.from }} → {{ c.to }}</span>
                    }
                </div>
            } @empty {
                <p class="muted">Henüz değişiklik yok.</p>
            }
            @if (history.value().totalCount > pageSize) {
                <p class="muted">Son {{ pageSize }} değişiklik gösteriliyor; hepsi projenin Kayıt Geçmişi sekmesindedir.</p>
            }
        } @else {
            <app-skeleton [rows]="3" />
        }
    `,
    styles: `
        :host { display: block; padding-top: 10px; border-top: 1px solid var(--line); font-size: 13px; }
        h4 { margin: 8px 0 6px; font-size: 13px; }
        .line { display: flex; flex-direction: column; gap: 1px; padding: 6px 0; border-bottom: 1px dashed var(--line); }
        .line:last-of-type { border-bottom: 0; }
        .meta, .muted { color: var(--muted); font-size: 12px; }
        .change { padding-left: 10px; color: var(--fg); }
        p { margin: 4px 0; }
    `,
})
export class WorkItemHistoryComponent {
    private readonly auditService = inject(AuditService);

    readonly projectId = input.required<number>();
    readonly workItemId = input.required<number>();
    /** The item's code, so a waiting link is worded from this item's side. */
    readonly code = input.required<string>();
    /** Changed by the panel after a save or a link change. */
    readonly version = input(0);

    protected readonly pageSize = PAGE_SIZE;

    protected readonly history = rxResource({
        params: () => ({ projectId: this.projectId(), workItemId: this.workItemId(), version: this.version() }),
        stream: ({ params }) => this.auditService.workItemLog(params.projectId, params.workItemId, 1, PAGE_SIZE),
    });

    protected readonly lines = computed(() =>
        (this.history.hasValue() ? this.history.value().items : [])
            .map(log => historyLine(log, this.code()))
            .filter((line): line is HistoryLine => line !== null));
}
