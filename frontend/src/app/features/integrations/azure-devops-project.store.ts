import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { of } from 'rxjs';
import { AzureDevOpsService } from './azure-devops.service';
import { AzureDevOpsWorkItemLink } from './models/azure-devops';

/** While items wait to be sent, the screen looks again this often: the background job runs every minute. */
export const AZURE_DEVOPS_REFRESH_MS = 30_000;

/**
 * One project's Azure DevOps state, shared by the Tasks tab's bar, the row badges and the task detail. Provided by the
 * project page; components that run elsewhere inject it optionally and show nothing without it.
 * Contract: docs/azure-devops.md → 10.
 */
@Injectable()
export class AzureDevOpsProjectStore {
    private readonly service = inject(AzureDevOpsService);

    readonly projectId = signal<number | null>(null);
    private readonly version = signal(0);

    readonly link = rxResource({
        params: () => (this.projectId() === null ? undefined : { id: this.projectId()!, v: this.version() }),
        stream: ({ params }) => this.service.getLink(params.id),
    });

    /** False until the company's connection is known to be on; then nothing of Azure DevOps is shown. */
    readonly available = computed(() => this.link.hasValue() && this.link.value().available);
    readonly linked = computed(() => this.available() && this.link.value()!.linked);

    readonly items = rxResource({
        params: () => (this.available() ? { id: this.projectId()!, v: this.version() } : undefined),
        stream: ({ params }) => (params ? this.service.workItemLinks(params.id) : of([])),
    });

    readonly byWorkItem = computed(() => new Map<number, AzureDevOpsWorkItemLink>(
        (this.items.hasValue() ? this.items.value() : []).map(l => [l.workItemId, l])));

    constructor() {
        const timer = setInterval(() => {
            if (this.linked() && this.link.value()!.pending > 0) this.reload();
        }, AZURE_DEVOPS_REFRESH_MS);
        inject(DestroyRef).onDestroy(() => clearInterval(timer));
    }

    reload(): void {
        this.version.update(v => v + 1);
    }

    /** A task's link was just written by "Yeniden gönder": show it without waiting for the list. */
    replace(item: AzureDevOpsWorkItemLink): void {
        if (this.items.hasValue()) {
            this.items.set([...this.items.value().filter(l => l.workItemId !== item.workItemId), item]);
        }
        this.reload();
    }
}

