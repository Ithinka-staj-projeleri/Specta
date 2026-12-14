import { Component, inject } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { RouterLink } from '@angular/router';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { ProjectTemplateService } from '../project-template.service';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';

/**
 * /admin/project-templates (company administrator): the company's project templates, inactive ones too (karar 15b).
 * A template is never deleted; it is made inactive in its editor. Contract: docs/work-items.md → 4.6
 */
@Component({
    selector: 'app-project-template-list-page',
    imports: [SkeletonComponent, RouterLink, EmptyStateComponent, StatusBadgeComponent],
    template: `
        <header class="page-head">
            <div>
                <h2>Proje Şablonları</h2>
                <p class="hint">
                    Yeni proje açılırken seçilebilen aşama ve görev listeleri. Bir projenin "Görevler" sekmesindeki
                    "Şablon olarak kaydet" ile de şablon oluşturulabilir. Şablon silinmez, pasife alınır.
                </p>
            </div>
            <a routerLink="/admin/project-templates/new" class="button primary">+ Yeni şablon</a>
        </header>

        @if (templates.error()) {
            <app-empty-state message="Liste yüklenemedi. Sayfayı yenileyip tekrar deneyin." />
        } @else if (templates.hasValue()) {
            @if (templates.value().length === 0) {
                <app-empty-state message="Henüz şablon yok. Yeni projeler aşamasız ve görevsiz açılır." />
            } @else {
                <div class="table-wrap">
                    <table>
                        <thead>
                            <tr><th>Şablon</th><th>Aşama</th><th>Görev</th><th>Durum</th><th></th></tr>
                        </thead>
                        <tbody>
                            @for (t of templates.value(); track t.id) {
                                <tr [class.inactive]="!t.isActive">
                                    <td>
                                        {{ t.name }}
                                        @if (t.description) { <div class="muted">{{ t.description }}</div> }
                                    </td>
                                    <td>{{ t.milestoneCount }}</td>
                                    <td>{{ t.workItemCount }}</td>
                                    <td class="status">
                                        @if (t.isActive) {
                                            <app-status-badge label="Aktif" tone="ok" />
                                        } @else {
                                            <app-status-badge label="Pasif" />
                                        }
                                    </td>
                                    <td class="actions">
                                        <a [routerLink]="['/admin/project-templates', t.id]" class="button small">Düzenle</a>
                                    </td>
                                </tr>
                            }
                        </tbody>
                    </table>
                </div>
            }
        } @else {
            <app-skeleton />
        }
    `,
    styleUrl: './project-template-list-page.component.scss',
})
export class ProjectTemplateListPageComponent {
    private readonly service = inject(ProjectTemplateService);
    protected readonly templates = rxResource({ stream: () => this.service.list() });
}
