import { Component, OnDestroy, OnInit, inject } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { AuthService } from '../../auth/auth.service';
import { ChatHubService } from '../../../features/chat/chat-hub.service';
import { ChatPanelService } from '../../../features/chat/chat-panel.service';
import { ChatPanelComponent } from '../../../features/chat/chat-panel/chat-panel.component';
import { SidebarComponent } from '../sidebar/sidebar.component';
import { TopbarComponent } from '../topbar/topbar.component';

@Component({
  selector: 'app-layout',
  imports: [RouterOutlet, SidebarComponent, TopbarComponent, ChatPanelComponent],
  host: { '[class.chat-open]': 'chatPanel.isOpen() && !auth.isPlatformAdmin()' },
  templateUrl: './layout.component.html',
  styleUrl: './layout.component.scss',
})
export class LayoutComponent implements OnInit, OnDestroy {
  protected readonly auth = inject(AuthService);
  protected readonly chatPanel = inject(ChatPanelService);
  private readonly chatHub = inject(ChatHubService);

  /** Permissions are not in the token: the session is read again each time the app opens (docs/configurability.md). */
  ngOnInit(): void {
    this.auth.refreshMe();
    // Mesajlar: live messages and the number on the top bar button while someone is signed in (docs/chat.md → 3).
    this.chatHub.start();
  }

  ngOnDestroy(): void {
    this.chatHub.stop();
  }
}
