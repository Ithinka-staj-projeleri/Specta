import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth/auth.service';
import { PasswordLinkService } from '../../core/auth/password-link.service';
import { fieldErrorsOf, problemOf } from '../../core/http/problem-details';

@Component({
  selector: 'app-login-page',
  imports: [FormsModule, RouterLink],
  templateUrl: './login-page.component.html',
  styleUrl: './login-page.component.scss',
})
export class LoginPageComponent {
  private _auth = inject(AuthService);
  private _router = inject(Router);

  private readonly _query = inject(ActivatedRoute).snapshot.queryParamMap;

  /** "Parolamı unuttum" needs mail to be set up (docs/email-invitations.md). */
  protected readonly emailEnabled = toSignal(inject(PasswordLinkService).emailEnabled$, { initialValue: false });

  /** Page the user tried to open (or was on when the session ended); opened again after sign-in. */
  private readonly _returnUrl = safeReturnUrl(this._query.get('returnUrl'));

  /** Shown when the user was sent here from another page (password just set, not signed in, or session ended). */
  readonly notice = this._query.has('passwordSet') ? 'Parolanız belirlendi. Giriş yapabilirsiniz.'
    : this._returnUrl ? 'Devam etmek için giriş yapın.' : '';

  /** Filled in for someone who has just set their password. */
  email: string = history.state?.email ?? '';
  password = '';
  error = signal('');
  loading = signal(false);

  submit(): void {
    if (!this.email || !this.password) {
      this.error.set('E-posta ve parola zorunludur.');
      return;
    }
    this.loading.set(true);
    this.error.set('');
    this._auth.login(this.email, this.password).subscribe({
      // A temporary password or the Platform Administrator goes to its own page, not to the page they came from.
      next: res => this._router.navigateByUrl(
        res.mustChangePassword || res.user.isPlatformAdmin ? this._auth.homeUrl() : this._returnUrl ?? this._auth.homeUrl()),
      error: (err: unknown) => {
        this.loading.set(false);
        this.error.set(loginErrorMessage(err));
      },
    });
  }
}

function loginErrorMessage(err: unknown): string {
  if (err instanceof HttpErrorResponse && err.status === 0) {
    return 'Sunucuya ulaşılamıyor.';
  }
  const problem = problemOf(err);
  // 401 carries "E-posta veya parola hatalı."; 500 never carries details.
  if (problem?.detail && problem.status !== 500) {
    return problem.detail;
  }
  const firstFieldError = Object.values(fieldErrorsOf(err))[0]?.[0];
  return firstFieldError ?? 'Giriş yapılamadı.';
}

/** Only pages of this app: "/projects/5" is fine, "https://..." or "//evil.com" is not. */
function safeReturnUrl(url: string | null): string | null {
  return url && url.startsWith('/') && !url.startsWith('//') && !url.startsWith('/login') ? url : null;
}
