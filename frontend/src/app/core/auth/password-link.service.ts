import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, catchError, map, of, shareReplay } from 'rxjs';
import { silentErrors } from '../http/problem-details';

export const AUTH_OPTIONS_URL = '/api/v1/auth/options';
export const FORGOT_PASSWORD_URL = '/api/v1/auth/forgot-password';
export const PASSWORD_LINK_URL = '/api/v1/auth/password-link';
export const SET_PASSWORD_URL = '/api/v1/auth/set-password';

/** Whose e-mailed link it is (backend: PasswordLinkDto). */
export interface PasswordLink {
    fullName: string;
    email: string;
    /** false: "Parolamı unuttum". */
    isInvitation: boolean;
    /** null for the Platform Administrator. */
    companyName: string | null;
}

/** The e-mailed links a person sets their own password with. Contract: docs/email-invitations.md. */
@Injectable({ providedIn: 'root' })
export class PasswordLinkService {
    private readonly http = inject(HttpClient);

    /** Whether the API can send mail; false also when it does not answer. Asked once, the same for everyone. */
    readonly emailEnabled$: Observable<boolean> = this.http
        .get<{ emailEnabled: boolean }>(AUTH_OPTIONS_URL, { context: silentErrors() })
        .pipe(map(o => o.emailEnabled), catchError(() => of(false)), shareReplay(1));

    /** Answers the same whether the address is a user's or not. */
    request(email: string, context?: HttpContext): Observable<void> {
        return this.http.post<void>(FORGOT_PASSWORD_URL, { email }, { context });
    }

    read(token: string, context?: HttpContext): Observable<PasswordLink> {
        return this.http.post<PasswordLink>(PASSWORD_LINK_URL, { token }, { context });
    }

    setPassword(token: string, newPassword: string, context?: HttpContext): Observable<void> {
        return this.http.post<void>(SET_PASSWORD_URL, { token, newPassword }, { context });
    }
}
