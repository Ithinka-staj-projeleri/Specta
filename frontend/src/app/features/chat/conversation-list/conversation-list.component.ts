import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, output, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { LookupService } from '../../../shared/services/lookup.service';
import { ConversationListItem, groupByKind } from '../models/chat';

/**
 * The left side of Mesajlar: conversations grouped as assistant, project groups and people, and the "+ Kişi" /
 * "+ Asistan" panels that start a new one. The page opens what is picked.
 */
@Component({
    selector: 'app-conversation-list',
    imports: [DatePipe, FormsModule],
    templateUrl: './conversation-list.component.html',
    styleUrl: './conversation-list.component.scss',
})
export class ConversationListComponent {
    private readonly lookup = inject(LookupService);

    readonly items = input.required<ConversationListItem[]>();
    /** The open conversation, to mark its row. */
    readonly activeId = input<number | null>(null);
    readonly activeProjectId = input<number | null>(null);
    readonly me = input.required<number>();

    readonly pick = output<ConversationListItem>();
    readonly newPerson = output<number>();
    readonly newAssistant = output<number | null>();

    protected readonly groups = computed(() => groupByKind(this.items()));
    protected readonly starting = signal<'person' | 'assistant' | null>(null);
    protected readonly pickedUser = signal<number | null>(null);
    protected readonly pickedProject = signal<number | null>(null);

    private readonly users = toSignal(this.lookup.users$);
    protected readonly people = computed(() => (this.users() ?? []).filter(u => u.id !== this.me()));
    protected readonly projects = toSignal(this.lookup.projects$);

    protected toggle(panel: 'person' | 'assistant'): void {
        this.starting.set(this.starting() === panel ? null : panel);
    }

    protected isActive(item: ConversationListItem): boolean {
        return item.id !== null
            ? item.id === this.activeId()
            : item.kind === 'Project' && this.activeId() !== null && item.projectId === this.activeProjectId();
    }

    protected startPerson(): void {
        const userId = this.pickedUser();
        if (!userId) return;
        this.starting.set(null);
        this.pickedUser.set(null);
        this.newPerson.emit(userId);
    }

    protected startAssistant(): void {
        this.starting.set(null);
        this.newAssistant.emit(this.pickedProject());
        this.pickedProject.set(null);
    }

    protected preview(item: ConversationListItem): string {
        const last = item.lastMessage;
        if (!last) return item.kind === 'Project' ? 'Henüz mesaj yok' : '';
        const who = last.authorKind === 'Assistant' ? 'Asistan' : last.sender?.id === this.me() ? 'Siz' : last.sender?.fullName;
        return item.kind === 'Direct' && who !== 'Siz' ? last.text : `${who}: ${last.text}`;
    }
}
