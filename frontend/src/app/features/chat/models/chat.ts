import { UserSummary } from '../../../shared/models/user-summary';

/** Kinds of conversation (backend: ConversationKind). Contract: docs/chat.md */
export type ConversationKind = 'Direct' | 'Project' | 'Assistant';

export type ChatAuthorKind = 'User' | 'Assistant';

/** A message; sender is null for the assistant (backend: ChatMessageDto). */
export interface ChatMessage {
    id: number;
    conversationId: number;
    authorKind: ChatAuthorKind;
    sender: UserSummary | null;
    text: string;
    /** UTC, ISO 8601. */
    createdAt: string;
}

/** A row of the list; id is null for a project whose group is not opened yet (backend: ConversationListItemDto). */
export interface ConversationListItem {
    id: number | null;
    kind: ConversationKind;
    title: string;
    projectId: number | null;
    projectCode: string | null;
    otherUser: UserSummary | null;
    lastMessage: ChatMessage | null;
    lastMessageAt: string | null;
    unreadCount: number;
}

/** One conversation (backend: ConversationDto). */
export interface Conversation {
    id: number;
    kind: ConversationKind;
    title: string;
    projectId: number | null;
    projectCode: string | null;
    projectName: string | null;
    members: UserSummary[];
    canWrite: boolean;
    cannotWriteReason: string | null;
    assistantEnabled: boolean;
}

export interface ChatMessagePage {
    items: ChatMessage[];
    hasMore: boolean;
}

export const MAX_MESSAGE = 4000;

export const KIND_TITLES: Record<ConversationKind, string> = {
    Assistant: 'Asistan',
    Project: 'Proje grupları',
    Direct: 'Kişiler',
};

/** Same rule as the backend's ChatRules.MentionsAssistant: "@asistan" as a word, in any case. */
export function mentionsAssistant(text: string): boolean {
    return /(^|[^\p{L}\p{N}_])@as[iıİI]stan(?![\p{L}\p{N}_])/iu.test(text);
}

/** Whether the assistant should answer after this message (docs/chat.md → 2). */
export function asksAssistant(conversation: Pick<Conversation, 'kind' | 'assistantEnabled'>, text: string): boolean {
    if (!conversation.assistantEnabled) return false;
    if (conversation.kind === 'Assistant') return true;
    return conversation.kind === 'Project' && mentionsAssistant(text);
}

/** Adds a message once, keeping the list in id order (a pushed message may arrive before or after the API's answer). */
export function addMessage(messages: ChatMessage[], message: ChatMessage): ChatMessage[] {
    if (messages.some(m => m.id === message.id)) return messages;
    return [...messages, message].sort((a, b) => a.id - b.id);
}

/** The list's sections, in this order; each one sorted as the API sent it (latest message first). */
export function groupByKind(items: ConversationListItem[]): { kind: ConversationKind; title: string; items: ConversationListItem[] }[] {
    return (['Assistant', 'Project', 'Direct'] as ConversationKind[])
        .map(kind => ({ kind, title: KIND_TITLES[kind], items: items.filter(i => i.kind === kind) }));
}
