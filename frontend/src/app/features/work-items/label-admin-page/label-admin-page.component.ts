import { Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { LabelService } from '../label.service';
import { LABEL_COLORS, Label, labelTextColor } from '../models/label';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';

/**
 * /admin/labels (company administrator): the company's labels for work items (karar 5); add, edit, deactivate.
 * A label is never deleted; an inactive one stays on the items that have it. Contract: docs/work-items.md → 4.5
 */
@Component({
    selector: 'app-label-admin-page',
    imports: [SkeletonComponent, FormsModule, EmptyStateComponent, StatusBadgeComponent],
    templateUrl: './label-admin-page.component.html',
    styleUrl: './label-admin-page.component.scss',
})
export class LabelAdminPageComponent {
    private readonly service = inject(LabelService);

    protected readonly labels = rxResource({ stream: () => this.service.list() });
    protected readonly colors = LABEL_COLORS;
    protected readonly labelTextColor = labelTextColor;

    /** undefined: no form; null: a new label. */
    protected readonly editing = signal<Label | null | undefined>(undefined);
    protected name = '';
    protected color = LABEL_COLORS[0];
    protected isActive = true;
    protected readonly saving = signal(false);
    protected readonly errors = signal<Record<string, string[]>>({});

    protected edit(label: Label | null): void {
        this.editing.set(label);
        this.name = label?.name ?? '';
        this.color = label?.color ?? LABEL_COLORS[0];
        this.isActive = label?.isActive ?? true;
        this.errors.set({});
    }

    protected errorFor(field: string): string | null {
        return this.errors()[field]?.[0] ?? null;
    }

    protected save(): void {
        const target = this.editing();
        if (target === undefined) {
            return;
        }
        const errors: Record<string, string[]> = {};
        if (!this.name.trim()) errors['name'] = ['Etiket adı zorunludur.'];
        if (!/^#[0-9A-Fa-f]{6}$/.test(this.color)) errors['color'] = ['Renk #RRGGBB biçiminde olmalıdır.'];
        this.errors.set(errors);
        if (Object.keys(errors).length > 0) {
            return;
        }

        const body = { name: this.name.trim(), color: this.color };
        const request = target === null
            ? this.service.create(body)
            : this.service.update(target.id, { ...body, isActive: this.isActive });

        this.saving.set(true);
        request.subscribe({
            next: () => {
                this.saving.set(false);
                this.editing.set(undefined);
                this.labels.reload();
            },
            // A taken name (409) comes as a message; field errors are shown under the fields.
            error: err => {
                this.saving.set(false);
                this.errors.set(fieldErrorsOf(err));
            },
        });
    }
}
