import { ChatMessage, ConversationListItem, addMessage, asksAssistant, groupByKind, mentionsAssistant } from './chat';

function message(id: number): ChatMessage {
    return { id, conversationId: 1, authorKind: 'User', sender: { id: 1, fullName: 'Elif' }, text: `m${id}`, createdAt: '' };
}

describe('mentionsAssistant', () => {
    it.each(['@asistan ne durumda?', 'Peki @Asistan', '@ASİSTAN', '@ASISTAN özetle', 'soru:@asistan.'])('true for %s', text => {
        expect(mentionsAssistant(text)).toBe(true);
    });

    it.each(['asistan', '@asistanlar', 'e@asistan.com', ''])('false for %s', text => {
        expect(mentionsAssistant(text)).toBe(false);
    });
});

describe('asksAssistant', () => {
    it('answers every message in an assistant conversation', () => {
        expect(asksAssistant({ kind: 'Assistant', assistantEnabled: true }, 'merhaba')).toBe(true);
    });

    it('answers in a project group only when mentioned', () => {
        expect(asksAssistant({ kind: 'Project', assistantEnabled: true }, 'merhaba')).toBe(false);
        expect(asksAssistant({ kind: 'Project', assistantEnabled: true }, '@asistan merhaba')).toBe(true);
    });

    it('never in a direct conversation or when the assistant is off', () => {
        expect(asksAssistant({ kind: 'Direct', assistantEnabled: true }, '@asistan')).toBe(false);
        expect(asksAssistant({ kind: 'Assistant', assistantEnabled: false }, 'merhaba')).toBe(false);
    });
});

describe('addMessage', () => {
    it('keeps id order and ignores a message it already has', () => {
        const list = addMessage(addMessage([message(1), message(3)], message(2)), message(3));
        expect(list.map(m => m.id)).toEqual([1, 2, 3]);
    });
});

describe('groupByKind', () => {
    it('puts the assistant first, then project groups, then people', () => {
        const item = (kind: ConversationListItem['kind']): ConversationListItem => ({
            id: 1, kind, title: kind, projectId: null, projectCode: null, otherUser: null, lastMessage: null,
            lastMessageAt: null, unreadCount: 0,
        });
        const groups = groupByKind([item('Direct'), item('Project'), item('Assistant')]);
        expect(groups.map(g => g.kind)).toEqual(['Assistant', 'Project', 'Direct']);
        expect(groups[1].title).toBe('Proje grupları');
    });
});
