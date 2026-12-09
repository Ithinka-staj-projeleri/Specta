import { Component, inject } from '@angular/core';
import { ChatHubService } from '../chat-hub.service';
import { ChatPanelService } from '../chat-panel.service';

/** The top bar's Mesajlar button: opens and closes the panel on the right, with the number of unread messages. */
@Component({
    selector: 'app-chat-button',
    templateUrl: './chat-button.component.html',
    styleUrl: './chat-button.component.scss',
})
export class ChatButtonComponent {
    protected readonly panel = inject(ChatPanelService);
    protected readonly unread = inject(ChatHubService).unreadCount;
}
