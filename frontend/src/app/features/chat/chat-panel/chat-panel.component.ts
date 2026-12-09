import { DatePipe } from '@angular/common';
import { Component, DestroyRef, ElementRef, computed, effect, inject, signal, untracked, viewChild } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { AuthService } from '../../../core/auth/auth.service';
import { problemOf } from '../../../core/http/problem-details';
import { EmptyStateComponent } from '../../../shared/components/empty-state/empty-state.component';
import { ChatHubService } from '../chat-hub.service';
import { ChatPanelService } from '../chat-panel.service';
import { ChatService } from '../chat.service';
import { ConversationListComponent } from '../conversation-list/conversation-list.component';
import { ChatMessage, Conversation, ConversationListItem, MAX_MESSAGE, addMessage, asksAssistant } from '../models/chat';

/**
 * Mesajlar, the panel on the right of every page: direct conversations, project groups and the assistant. It shows the
 * list, or one conversation with a way back to it. Other screens open a conversation through ChatPanelService.
 * Contract: docs/chat.md
 */
@Component({
    selector: 'app-chat-panel',
    imports: [DatePipe, FormsModule, RouterLink, EmptyStateComponent, ConversationListComponent],
    templateUrl: './chat-panel.component.html',
    styleUrl: './chat-panel.component.scss',
})
export class ChatPanelComponent {
    private readonly chat = inject(ChatService);
    private readonly hub = inject(ChatHubService);
    private readonly auth = inject(AuthService);
    protected readonly panel = inject(ChatPanelService);

    private readonly thread = viewChild<ElementRef<HTMLElement>>('thread');

    protected readonly maxMessage = MAX_MESSAGE;
    protected readonly me = computed(() => this.auth.user()?.id ?? 0);

    protected readonly items = signal<ConversationListItem[]>([]);

    protected readonly conversation = signal<Conversation | null>(null);
    protected readonly messages = signal<ChatMessage[]>([]);
    protected readonly hasMore = signal(false);
    protected readonly loadingOlder = signal(false);

    protected readonly draft = signal('');
    protected readonly sending = signal(false);
    protected readonly thinking = signal(false);
    protected readonly replyError = signal<string | null>(null);

    /** An assistant conversation whose last message is the person's: its answer failed or the page was closed meanwhile. */
    protected readonly unanswered = computed(() => {
        const conversation = this.conversation();
        const last = this.messages().at(-1);
        return conversation?.kind === 'Assistant' && conversation.assistantEnabled && conversation.canWrite
            && last?.authorKind === 'User' && !this.thinking() && !this.sending();
    });

    constructor() {
        const destroyRef = inject(DestroyRef);
        this.loadList();

        // "Ekiple konuş" and the like: open what another screen asked for, once.
        effect(() => {
            const target = this.panel.target();
            if (!target) return;
            untracked(() => {
                this.panel.target.set(null);
                this.openWith('projectId' in target
                    ? this.chat.openProject(target.projectId)
                    : this.chat.openDirect(target.userId));
            });
        });

        this.hub.messages$.pipe(takeUntilDestroyed(destroyRef)).subscribe(message => this.onPushed(message));
        this.hub.reconnected$.pipe(takeUntilDestroyed(destroyRef)).subscribe(() => {
            this.loadList();
            const open = this.conversation();
            if (open) this.loadMessages(open.id);
        });
    }

    protected open(item: ConversationListItem): void {
        if (item.id !== null) this.select(item.id);
        else if (item.projectId !== null) this.openWith(this.chat.openProject(item.projectId));
    }

    protected startPerson(userId: number): void {
        this.openWith(this.chat.openDirect(userId));
    }

    protected startAssistant(projectId: number | null): void {
        this.openWith(this.chat.startAssistant(projectId));
    }

    /** Back to the list. */
    protected back(): void {
        this.conversation.set(null);
        this.messages.set([]);
        this.replyError.set(null);
        this.thinking.set(false);
    }

    protected onKey(event: KeyboardEvent): void {
        // Enter sends; Shift+Enter starts a new line.
        if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
            event.preventDefault();
            this.send();
        }
    }

    protected send(): void {
        const conversation = this.conversation();
        const text = this.draft().trim();
        if (!conversation || !text || this.sending()) return;

        this.sending.set(true);
        this.replyError.set(null);
        this.chat.send(conversation.id, text).subscribe({
            next: message => {
                this.sending.set(false);
                this.draft.set('');
                this.append(message);
                // An assistant conversation takes its title from its first message.
                if (conversation.kind === 'Assistant' && this.messages().length === 1) this.refreshTitle(conversation.id);
                if (asksAssistant(conversation, text)) this.askAssistant();
            },
            error: () => this.sending.set(false),
        });
    }

    /** Also "Tekrar sor" after a failure: the person's message is already saved. */
    protected askAssistant(): void {
        const conversation = this.conversation();
        if (!conversation) return;

        this.thinking.set(true);
        this.replyError.set(null);
        this.chat.assistantReply(conversation.id).subscribe({
            next: message => {
                this.thinking.set(false);
                if (this.conversation()?.id === conversation.id) this.append(message);
            },
            error: error => {
                this.thinking.set(false);
                this.replyError.set(problemOf(error)?.detail ?? 'Asistan şu an cevap veremedi.');
            },
        });
    }

    protected loadOlder(): void {
        const conversation = this.conversation();
        const first = this.messages()[0];
        if (!conversation || !first || this.loadingOlder()) return;

        this.loadingOlder.set(true);
        this.chat.messages(conversation.id, first.id).subscribe({
            next: page => {
                this.loadingOlder.set(false);
                this.messages.update(list => [...page.items, ...list]);
                this.hasMore.set(page.hasMore);
            },
            error: () => this.loadingOlder.set(false),
        });
    }

    /** The day line above a message: shown when the day changes. */
    protected startsDay(index: number): boolean {
        const list = this.messages();
        return index === 0 || list[index].createdAt.slice(0, 10) !== list[index - 1].createdAt.slice(0, 10);
    }

    protected isMine(message: ChatMessage): boolean {
        return message.sender?.id === this.me();
    }

    /** Opens (or creates) a conversation and shows it; the list is read again, since it may be new. */
    private openWith(request: Observable<Conversation>): void {
        request.subscribe(conversation => {
            this.loadList();
            this.show(conversation);
        });
    }

    private select(id: number): void {
        if (this.conversation()?.id === id) return;
        this.chat.get(id).subscribe(conversation => this.show(conversation));
    }

    private show(conversation: Conversation): void {
        if (this.conversation()?.id === conversation.id) return;
        this.replyError.set(null);
        this.thinking.set(false);
        this.messages.set([]);
        this.conversation.set(conversation);
        this.loadMessages(conversation.id);
    }

    private refreshTitle(id: number): void {
        this.loadList();
        this.chat.get(id).subscribe(fresh => {
            if (this.conversation()?.id === id) this.conversation.set(fresh);
        });
    }

    private loadMessages(id: number): void {
        this.chat.messages(id).subscribe(page => {
            if (this.conversation()?.id !== id) return;
            this.messages.set(page.items);
            this.hasMore.set(page.hasMore);
            this.scrollToEnd();
            this.markRead(id);
        });
    }

    private loadList(): void {
        this.chat.list().subscribe(items => this.items.set(items));
    }

    private onPushed(message: ChatMessage): void {
        const open = this.conversation();
        const isOpen = open?.id === message.conversationId;
        if (isOpen) {
            this.append(message);
            this.markRead(message.conversationId);
        }

        const known = this.items().some(i => i.id === message.conversationId);
        if (!known) {
            this.loadList();
            return;
        }

        const unread = !isOpen && message.sender?.id !== this.me();
        this.items.update(items => items
            .map(i => i.id === message.conversationId
                ? { ...i, lastMessage: message, lastMessageAt: message.createdAt, unreadCount: i.unreadCount + (unread ? 1 : 0) }
                : i)
            .sort((a, b) => (b.lastMessageAt ?? '').localeCompare(a.lastMessageAt ?? '')));
    }

    private append(message: ChatMessage): void {
        this.messages.update(list => addMessage(list, message));
        this.scrollToEnd();
    }

    private markRead(id: number): void {
        this.items.update(items => items.map(i => (i.id === id ? { ...i, unreadCount: 0 } : i)));
        this.chat.markRead(id).subscribe({ next: () => this.hub.refreshUnread(), error: () => undefined });
    }

    private scrollToEnd(): void {
        setTimeout(() => {
            const element = this.thread()?.nativeElement;
            if (element) element.scrollTop = element.scrollHeight;
        });
    }
}
