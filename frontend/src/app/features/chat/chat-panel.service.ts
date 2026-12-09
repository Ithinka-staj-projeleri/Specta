import { Injectable, signal } from '@angular/core';

/** What the panel should open when it is asked from another screen (the project's "Ekiple konuş"). */
export type ChatTarget = { projectId: number } | { userId: number };

const OPEN_KEY = 'specta.chatPanelOpen';

/**
 * Mesajlar is a panel on the right of every page, opened from the top bar (docs/chat.md → 6). Whether it is open is
 * remembered in this browser only, as a convenience.
 */
@Injectable({ providedIn: 'root' })
export class ChatPanelService {
    readonly isOpen = signal(readOpen());

    /** Set by openProject / openUser; the panel opens that conversation and clears it. */
    readonly target = signal<ChatTarget | null>(null);

    toggle(): void {
        this.setOpen(!this.isOpen());
    }

    close(): void {
        this.setOpen(false);
    }

    openProject(projectId: number): void {
        this.target.set({ projectId });
        this.setOpen(true);
    }

    openUser(userId: number): void {
        this.target.set({ userId });
        this.setOpen(true);
    }

    private setOpen(open: boolean): void {
        this.isOpen.set(open);
        try {
            localStorage.setItem(OPEN_KEY, open ? '1' : '0');
        } catch {
            // Storage may be blocked; the panel still works for this visit.
        }
    }
}

function readOpen(): boolean {
    try {
        return localStorage.getItem(OPEN_KEY) === '1';
    } catch {
        return false;
    }
}
