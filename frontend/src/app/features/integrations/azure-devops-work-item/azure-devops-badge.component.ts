import { Component, computed, inject, input } from '@angular/core';
import { AzureDevOpsProjectStore } from '../azure-devops-project.store';
import { AZURE_DEVOPS_SYNC_STATUS_LABELS } from '../models/azure-devops';

/**
 * A task row's Azure DevOps number (#1234); red when sending failed, faded while waiting. Nothing without a link or
 * outside the project page. Contract: docs/azure-devops.md → 10.
 */
@Component({
    selector: 'app-azure-devops-badge',
    template: `
        @if (link(); as l) {
        <span class="badge" [class.failed]="l.status === 'Failed'" [class.waiting]="l.status !== 'Synced' && l.status !== 'Failed'"
            [title]="title()">{{ l.externalId ? '#' + l.externalId : 'Azure' }}</span>
        }
    `,
    styles: `
        .badge { padding: 0 6px; border: 1px solid var(--info); border-radius: 4px; color: var(--info); font-size: 12px; white-space: nowrap; }
        .badge.waiting { opacity: .6; }
        .badge.failed { border-color: var(--bad); color: var(--bad); }
    `,
})
export class AzureDevOpsBadgeComponent {
    private readonly store = inject(AzureDevOpsProjectStore, { optional: true });

    readonly workItemId = input.required<number>();

    protected readonly link = computed(() =>
        (this.store?.available() ? this.store.byWorkItem().get(this.workItemId()) ?? null : null));

    protected readonly title = computed(() => {
        const l = this.link();
        if (!l) return '';
        const status = `Azure DevOps: ${AZURE_DEVOPS_SYNC_STATUS_LABELS[l.status]}`;
        return l.lastError ? `${status}. ${l.lastError}` : status;
    });
}
