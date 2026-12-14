import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { AuthService } from '../../../core/auth/auth.service';
import { ConfirmDialogComponent } from '../../../shared/components/confirm-dialog/confirm-dialog.component';
import { AzureDevOpsLinkDialogComponent } from '../azure-devops-link-dialog/azure-devops-link-dialog.component';
import { AzureDevOpsProjectStore } from '../azure-devops-project.store';
import { AzureDevOpsService } from '../azure-devops.service';
import { AzureDevOpsProjectLink, syncSummary } from '../models/azure-devops';

/**
 * The Azure DevOps strip on top of the Tasks tab. Hidden while the company has no active connection. Not linked: Proje
 * Yönetimi links it. Linked: the Azure project, what waits or failed, and "Şimdi eşitle" for everyone.
 * Contract: docs/azure-devops.md → 10.
 */
@Component({
    selector: 'app-azure-devops-project-bar',
    imports: [AzureDevOpsLinkDialogComponent, ConfirmDialogComponent],
    templateUrl: './azure-devops-project-bar.component.html',
    styleUrl: './azure-devops-project-bar.component.scss',
})
export class AzureDevOpsProjectBarComponent {
    private readonly service = inject(AzureDevOpsService);
    private readonly auth = inject(AuthService);
    protected readonly store = inject(AzureDevOpsProjectStore);

    readonly projectId = input.required<number>();
    /** The project takes no records: nothing is pulled or sent, so only the link is shown. */
    readonly readOnly = input(false);

    protected readonly canManage = computed(() => this.auth.hasPermission('ProjectManagement'));
    protected readonly link = computed<AzureDevOpsProjectLink | null>(() =>
        (this.store.available() ? this.store.link.value()! : null));

    protected readonly editing = signal(false);
    protected readonly removing = signal(false);
    protected readonly syncing = signal(false);
    protected readonly message = signal<string | null>(null);

    constructor() {
        effect(() => {
            const id = this.projectId();
            untracked(() => this.store.projectId.set(id));
        });
    }

    protected linked(link: AzureDevOpsProjectLink): void {
        this.editing.set(false);
        this.store.link.set(link);
        this.store.reload();
        this.message.set(link.pending > 0
            ? `Bağlandı. ${link.pending} görev bir dakika içinde Azure DevOps'a gönderilecek.`
            : 'Bağlantı kaydedildi.');
    }

    protected sync(): void {
        this.syncing.set(true);
        this.message.set(null);
        this.service.sync(this.projectId()).subscribe({
            next: result => {
                this.syncing.set(false);
                this.message.set(syncSummary(result));
                this.store.reload();
            },
            // The reason (token expired, Azure not answering...) comes as a message from the error interceptor.
            error: () => this.syncing.set(false),
        });
    }

    protected remove(): void {
        this.removing.set(false);
        this.service.removeLink(this.projectId()).subscribe(() => {
            this.message.set('Bağlantı kaldırıldı. Azure DevOps\'taki işler silinmedi.');
            this.store.reload();
        });
    }
}
