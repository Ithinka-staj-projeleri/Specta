import { Component, computed, inject, input, signal } from '@angular/core';
import { LocalDatePipe } from '../../../shared/pipes/local-date-pipe';
import { AzureDevOpsProjectStore } from '../azure-devops-project.store';
import { AzureDevOpsService } from '../azure-devops.service';
import { AZURE_DEVOPS_SYNC_STATUS_LABELS } from '../models/azure-devops';

/**
 * Azure DevOps in the task detail: the item in Azure, its state there, the last synchronization, the last error, and
 * "Yeniden gönder" / "Azure DevOps'a gönder". Shown only when the project is linked. Contract: docs/azure-devops.md → 6.3, 10.
 */
@Component({
    selector: 'app-azure-devops-work-item',
    imports: [LocalDatePipe],
    templateUrl: './azure-devops-work-item.component.html',
    styleUrl: './azure-devops-work-item.component.scss',
})
export class AzureDevOpsWorkItemComponent {
    private readonly service = inject(AzureDevOpsService);
    protected readonly store = inject(AzureDevOpsProjectStore, { optional: true });

    readonly projectId = input.required<number>();
    readonly workItemId = input.required<number>();
    readonly readOnly = input(false);

    protected readonly statusLabels = AZURE_DEVOPS_SYNC_STATUS_LABELS;
    protected readonly visible = computed(() => !!this.store?.linked());
    protected readonly link = computed(() => this.store?.byWorkItem().get(this.workItemId()) ?? null);
    protected readonly sending = signal(false);

    protected send(): void {
        this.sending.set(true);
        this.service.sendWorkItem(this.projectId(), this.workItemId()).subscribe({
            next: link => {
                this.sending.set(false);
                this.store?.replace(link);
            },
            error: () => this.sending.set(false),
        });
    }
}
