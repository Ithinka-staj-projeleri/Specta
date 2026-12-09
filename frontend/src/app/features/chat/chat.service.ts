import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { silentErrors } from '../../core/http/problem-details';
import { ChatMessage, ChatMessagePage, Conversation, ConversationListItem } from './models/chat';

/** Mesajlar's API. New messages also arrive over the hub (ChatHubService). Contract: docs/chat.md */
@Injectable({ providedIn: 'root' })
export class ChatService {
    private readonly http = inject(HttpClient);
    private readonly url = '/api/v1/chat';

    list(): Observable<ConversationListItem[]> {
        return this.http.get<ConversationListItem[]>(`${this.url}/conversations`);
    }

    unreadCount(): Observable<{ count: number }> {
        return this.http.get<{ count: number }>(`${this.url}/unread-count`, { context: silentErrors() });
    }

    openDirect(userId: number): Observable<Conversation> {
        return this.http.post<Conversation>(`${this.url}/conversations/direct`, { userId });
    }

    openProject(projectId: number): Observable<Conversation> {
        return this.http.post<Conversation>(`${this.url}/conversations/project`, { projectId });
    }

    startAssistant(projectId: number | null): Observable<Conversation> {
        return this.http.post<Conversation>(`${this.url}/conversations/assistant`, { projectId });
    }

    get(id: number): Observable<Conversation> {
        return this.http.get<Conversation>(`${this.url}/conversations/${id}`);
    }

    /** Oldest first; beforeId for older ones. */
    messages(id: number, beforeId?: number): Observable<ChatMessagePage> {
        const params: Record<string, number> = beforeId ? { beforeId } : {};
        return this.http.get<ChatMessagePage>(`${this.url}/conversations/${id}/messages`, { params });
    }

    send(id: number, text: string): Observable<ChatMessage> {
        return this.http.post<ChatMessage>(`${this.url}/conversations/${id}/messages`, { text });
    }

    /** Silent: the page shows why the assistant could not answer next to the conversation, with "Tekrar sor". */
    assistantReply(id: number): Observable<ChatMessage> {
        return this.http.post<ChatMessage>(`${this.url}/conversations/${id}/assistant-reply`, {}, { context: silentErrors() });
    }

    markRead(id: number): Observable<void> {
        return this.http.post<void>(`${this.url}/conversations/${id}/read`, {}, { context: silentErrors() });
    }
}
