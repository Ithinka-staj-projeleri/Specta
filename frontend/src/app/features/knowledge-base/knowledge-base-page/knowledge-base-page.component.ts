import { DatePipe } from '@angular/common';
import { Component, computed, inject, signal } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { StatusBadgeComponent } from '../../../shared/components/status-badge/status-badge.component';
import { saveBlob } from '../../work-items/attachment.service';
import { KnowledgeBaseService } from '../knowledge-base.service';
import {
    DOCUMENT_STATUS, KNOWLEDGE_ACCEPT, KnowledgeAnswer, KnowledgeDocument, MAX_QUESTION, formatSize,
} from '../models/knowledge-base';
import { SkeletonComponent } from '../../../shared/components/skeleton/skeleton.component';

/**
 * /knowledge-base: questions answered from the company's documents, and the documents themselves. Anyone in the company
 * asks and downloads; company administrators add, index again and remove. Contract: docs/knowledge-base.md
 */
@Component({
    selector: 'app-knowledge-base-page',
    imports: [SkeletonComponent, DatePipe, FormsModule, EmptyStateComponent, StatusBadgeComponent],
    templateUrl: './knowledge-base-page.component.html',
    styleUrl: './knowledge-base-page.component.scss',
})
export class KnowledgeBasePageComponent {
    private readonly service = inject(KnowledgeBaseService);

    protected readonly status = rxResource({ stream: () => this.service.status() });
    protected readonly documents = rxResource({
        params: () => (this.status.value()?.available ? true : undefined),
        stream: () => this.service.list(),
    });

    protected readonly maxQuestion = MAX_QUESTION;
    protected readonly accept = KNOWLEDGE_ACCEPT;
    protected readonly statusOf = DOCUMENT_STATUS;
    protected readonly formatSize = formatSize;

    protected readonly question = signal('');
    protected readonly asking = signal(false);
    protected readonly answer = signal<KnowledgeAnswer | null>(null);
    /** The question the answer is for; the box may already hold the next one. */
    protected readonly askedQuestion = signal('');

    protected readonly uploading = signal<string | null>(null);
    /** The document being indexed again or removed. */
    protected readonly busyId = signal<number | null>(null);
    protected readonly confirmingRemove = signal<number | null>(null);

    protected readonly readyCount = computed(
        () => (this.documents.value() ?? []).filter(d => d.status === 'Indexed').length);

    protected ask(): void {
        const question = this.question().trim();
        if (!question || this.asking()) {
            return;
        }

        this.asking.set(true);
        this.service.ask(question).subscribe({
            next: answer => {
                this.asking.set(false);
                this.askedQuestion.set(question);
                this.answer.set(answer);
            },
            // The error interceptor shows the API's message (switched off, limit reached, service busy...).
            error: () => this.asking.set(false),
        });
    }

    /** Enter asks, Shift+Enter starts a new line. */
    protected onQuestionKey(event: KeyboardEvent): void {
        if (event.key === 'Enter' && !event.shiftKey) {
            event.preventDefault();
            this.ask();
        }
    }

    protected upload(input: HTMLInputElement): void {
        const file = input.files?.[0];
        input.value = '';
        if (!file || this.uploading()) {
            return;
        }

        this.uploading.set(file.name);
        this.service.upload(file).subscribe({
            next: () => {
                this.uploading.set(null);
                this.documents.reload();
            },
            // A failed index still saves the document (status "İşlenemedi"); the list shows it.
            error: () => {
                this.uploading.set(null);
                this.documents.reload();
            },
        });
    }

    protected reindex(document: KnowledgeDocument): void {
        this.busyId.set(document.id);
        this.service.reindex(document.id).subscribe({
            next: () => this.done(),
            error: () => this.done(),
        });
    }

    /** First click asks, second click removes (the same as work item attachments). */
    protected remove(document: KnowledgeDocument): void {
        if (this.confirmingRemove() !== document.id) {
            this.confirmingRemove.set(document.id);
            return;
        }

        this.confirmingRemove.set(null);
        this.busyId.set(document.id);
        this.service.remove(document.id).subscribe({
            next: () => this.done(),
            error: () => this.done(),
        });
    }

    protected download(documentId: number, fileName: string): void {
        this.service.download(documentId).subscribe(blob => saveBlob(blob, fileName));
    }

    private done(): void {
        this.busyId.set(null);
        this.documents.reload();
    }
}
