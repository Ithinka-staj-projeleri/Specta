import { Component, OnInit, computed, inject, input, output, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { of } from 'rxjs';
import { fieldErrorsOf } from '../../../core/http/problem-details';
import { AzureDevOpsService } from '../azure-devops.service';
import { AzureDevOpsProjectLink } from '../models/azure-devops';
import { ToastService } from '../../../shared/services/toast.service';

/**
 * Links the project to an Azure DevOps project (Proje Yönetimi): the Azure project, the work item type new tasks open as,
 * an optional area, and whether the project's existing tasks are sent too. Contract: docs/azure-devops.md → 6.2, 10.
 */
@Component({
    selector: 'app-azure-devops-link-dialog',
    imports: [FormsModule],
    templateUrl: './azure-devops-link-dialog.component.html',
    styleUrl: './azure-devops-link-dialog.component.scss',
})
export class AzureDevOpsLinkDialogComponent implements OnInit {
    private readonly toast = inject(ToastService);
    private readonly service = inject(AzureDevOpsService);

    readonly projectId = input.required<number>();
    /** The current link when changing it; the Azure project can then not be changed (remove the link first). */
    readonly current = input<AzureDevOpsProjectLink | null>(null);
    readonly saved = output<AzureDevOpsProjectLink>();
    readonly cancelled = output<void>();

    protected readonly azureProjects = rxResource({ stream: () => this.service.azureProjects() });

    protected readonly azureProjectId = signal('');
    protected workItemType = '';
    protected areaPath = '';
    protected sendExistingItems = true;

    protected readonly types = rxResource({
        params: () => this.azureProjectId() || undefined,
        stream: ({ params }) => (params ? this.service.workItemTypes(params) : of([])),
    });

    protected readonly typeList = computed(() => (this.types.hasValue() ? this.types.value() : []));
    protected readonly changing = computed(() => !!this.current()?.linked);

    protected readonly saving = signal(false);
    protected readonly errors = signal<Record<string, string[]>>({});

    ngOnInit(): void {
        const link = this.current();
        if (link?.linked) {
            this.azureProjectId.set(link.azureProjectId ?? '');
            this.workItemType = link.workItemType ?? '';
            this.areaPath = link.areaPath ?? '';
            this.sendExistingItems = false;
        }
    }

    protected chooseProject(id: string): void {
        this.azureProjectId.set(id);
        this.workItemType = '';
        this.errors.set({});
    }

    protected errorFor(field: string): string | null {
        return this.errors()[field]?.[0] ?? null;
    }

    protected save(): void {
        const errors: Record<string, string[]> = {};
        if (!this.azureProjectId()) errors['azureProjectId'] = ['Azure DevOps projesi seçilmelidir.'];
        if (!this.workItemType) errors['workItemType'] = ['İş türü seçilmelidir.'];
        if (Object.keys(errors).length) {
            this.errors.set(errors);
            return;
        }

        this.saving.set(true);
        this.service.saveLink(this.projectId(), {
            azureProjectId: this.azureProjectId(),
            workItemType: this.workItemType,
            areaPath: this.areaPath.trim() || null,
            sendExistingItems: this.sendExistingItems,
        }).subscribe({
            next: link => {
                this.saving.set(false);
                this.toast.success('Azure DevOps bağlantısı kaydedildi.');
                this.saved.emit(link);
            },
            error: err => {
                this.saving.set(false);
                this.errors.set(fieldErrorsOf(err));
            },
        });
    }
}
