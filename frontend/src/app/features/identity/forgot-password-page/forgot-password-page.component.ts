import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { PasswordLinkService } from '../../../core/auth/password-link.service';
import { silentErrors } from '../../../core/http/problem-details';
import { formErrorMessage } from '../models/password';

/** /forgot-password: asks for a password link by e-mail (docs/email-invitations.md). */
@Component({
  selector: 'app-forgot-password-page',
  imports: [FormsModule, RouterLink],
  templateUrl: './forgot-password-page.component.html',
  styleUrl: '../change-password-page/change-password-page.component.scss',
})
export class ForgotPasswordPageComponent {
  private readonly links = inject(PasswordLinkService);

  email = '';
  protected readonly error = signal('');
  protected readonly sending = signal(false);
  protected readonly sent = signal(false);

  submit(): void {
    if (!this.email.trim()) {
      this.error.set('E-posta zorunludur.');
      return;
    }
    this.error.set('');
    this.sending.set(true);
    this.links.request(this.email.trim(), silentErrors()).subscribe({
      next: () => this.sent.set(true),
      error: (err: unknown) => {
        this.sending.set(false);
        this.error.set(formErrorMessage(err, 'Bağlantı istenemedi.'));
      },
    });
  }
}
