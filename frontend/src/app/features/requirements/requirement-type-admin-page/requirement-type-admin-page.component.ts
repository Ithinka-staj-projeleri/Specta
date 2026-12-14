import { Component, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { RequirementTypeOption } from '../models/requirement';
import { RequirementTypeService } from '../requirement-type.service';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';

/**
 * /admin/requirement-types (company administrator): the company's requirement types; add, rename, deactivate.
 * A type is never deleted; an inactive one stays on the requirements that have it.
 */
@Component({
    selector: 'app-requirement-type-admin-page',
    imports: [SkeletonComponent, FormsModule, EmptyStateComponent, StatusBadgeComponent],
    templateUrl: './requirement-type-admin-page.component.html',
    styleUrl: '../../work-items/label-admin-page/label-admin-page.component.scss',
})
export class RequirementTypeAdminPageComponent {
    private readonly service = inject(RequirementTypeService);

    protected readonly types = rxResource({ stream: () => this.service.list() });

    /** undefined: no form; null: a new type. */
    protected readonly editing = signal<RequirementTypeOption | null | undefined>(undefined);
    protected name = '';
    protected isActive = true;
    protected readonly saving = signal(false);
    protected readonly errors = signal<Record<string, string[]>>({});

    protected edit(type: RequirementTypeOption | null): void {
        this.editing.set(type);
        this.name = type?.name ?? '';
        this.isActive = type?.isActive ?? true;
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
        if (!this.name.trim()) {
            this.errors.set({ name: ['Tür adı zorunludur.'] });
            return;
        }
        this.errors.set({});

        const body = { name: this.name.trim() };
        const request = target === null
            ? this.service.create(body)
            : this.service.update(target.id, { ...body, isActive: this.isActive });

        this.saving.set(true);
        request.subscribe({
            next: () => {
                this.saving.set(false);
                this.editing.set(undefined);
                this.types.reload();
            },
            // A taken name (409) comes as a message; field errors are shown under the fields.
            error: err => {
                this.saving.set(false);
                this.errors.set(fieldErrorsOf(err));
            },
        });
    }
}
