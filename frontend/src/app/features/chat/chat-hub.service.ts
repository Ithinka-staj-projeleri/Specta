import { Injectable, inject, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { Subject } from 'rxjs';
import { AuthService } from '../../core/auth/auth.service';
import { ChatService } from './chat.service';
import { ChatMessage } from './models/chat';

/**
 * The live channel of Mesajlar (/hubs/chat, docs/chat.md → 3) and the number on the top bar button. Started by the layout while
 * someone is signed in. The hub only pushes; everything is written through the API.
 */
@Injectable({ providedIn: 'root' })
export class ChatHubService {
    private readonly auth = inject(AuthService);
    private readonly chat = inject(ChatService);

    private connection: HubConnection | null = null;

    /** Every new message of a conversation the user sees, theirs too. */
    readonly messages$ = new Subject<ChatMessage>();

    /** After a lost connection comes back: an open conversation reads its messages again. */
    readonly reconnected$ = new Subject<void>();

    readonly unreadCount = signal(0);

    start(): void {
        if (this.connection || this.auth.isPlatformAdmin() || !this.auth.token()) return;

        const connection = new HubConnectionBuilder()
            .withUrl('/hubs/chat', { accessTokenFactory: () => this.auth.token() ?? '' })
            .withAutomaticReconnect()
            .configureLogging(LogLevel.Warning)
            .build();
        connection.on('messageCreated', (message: ChatMessage) => {
            this.messages$.next(message);
            if (message.sender?.id !== this.auth.user()?.id) this.refreshUnread();
        });
        connection.onreconnected(() => {
            this.reconnected$.next();
            this.refreshUnread();
        });

        this.connection = connection;
        // A failed start leaves the page working without live messages; the list is still read from the API.
        connection.start().catch(() => undefined);
        this.refreshUnread();
    }

    stop(): void {
        const connection = this.connection;
        this.connection = null;
        if (connection && connection.state !== HubConnectionState.Disconnected) connection.stop().catch(() => undefined);
    }

    refreshUnread(): void {
        if (!this.auth.token() || this.auth.isPlatformAdmin()) return;
        this.chat.unreadCount().subscribe({ next: r => this.unreadCount.set(r.count), error: () => undefined });
    }
}
