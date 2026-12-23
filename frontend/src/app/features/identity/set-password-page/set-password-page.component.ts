import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/auth/auth.service';
import { PasswordLink, PasswordLinkService } from '../../../core/auth/password-link.service';
import { silentErrors } from '../../../core/http/problem-details';
import { PASSWORD_MIN_LENGTH, checkRepeatedPassword, formErrorMessage } from '../models/password';

/**
 * /set-password#<token>: opened from the invitation or the "Parolamı unuttum" mail (docs/email-invitations.md). Open to
 * everyone: whoever is signed in on this browser is signed out only once the password is set.
 */
@Component({
  selector: 'app-set-password-page',
  imports: [FormsModule, RouterLink],
  templateUrl: './set-password-page.component.html',
  styleUrl: '../change-password-page/change-password-page.component.scss',
})
export class SetPasswordPageComponent {
  private readonly auth = inject(AuthService);
  private readonly links = inject(PasswordLinkService);
  private readonly router = inject(Router);
  private readonly token = inject(ActivatedRoute).snapshot.fragment ?? '';

  protected readonly minLength = PASSWORD_MIN_LENGTH;
  protected readonly link = signal<PasswordLink | null>(null);
  /** The link cannot be used: nothing but the message is shown. */
  protected readonly linkError = signal('');

  newPassword = '';
  repeatPassword = '';
  protected readonly error = signal('');
  protected readonly saving = signal(false);

  constructor() {
    if (!this.token) {
      this.linkError.set('Bağlantı eksik. E-postadaki adresin tamamını açın.');
      return;
    }
    this.links.read(this.token, silentErrors()).subscribe({
      next: link => this.link.set(link),
      error: (err: unknown) => this.linkError.set(formErrorMessage(err, 'Bağlantı açılamadı.')),
    });
  }

  submit(): void {
    const problem = checkRepeatedPassword(this.newPassword, this.repeatPassword);
    this.error.set(problem ?? '');
    if (problem) {
      return;
    }
    this.saving.set(true);
    this.links.setPassword(this.token, this.newPassword, silentErrors()).subscribe({
      next: () => {
        this.auth.endSession();
        this.router.navigate(['/login'], { queryParams: { passwordSet: 1 }, state: { email: this.link()?.email } });
      },
      error: (err: unknown) => {
        this.saving.set(false);
        this.error.set(formErrorMessage(err, 'Parola belirlenemedi.'));
      },
    });
  }
}
