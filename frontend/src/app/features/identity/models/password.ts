import { HttpErrorResponse } from '@angular/common/http';
import { fieldErrorsOf, problemOf } from '../../../core/http/problem-details';

/** Same rule as the backend's PasswordRules (docs/multi-tenancy.md → Parola). */
export const PASSWORD_MIN_LENGTH = 12;

/** The password change form's own check before sending; the API checks the same and more ("Mevcut parola hatalı."). */
export function checkNewPassword(current: string, next: string, repeat: string): string | null {
    if (!current || !next) return 'Mevcut ve yeni parola zorunludur.';
    if (next === current) return 'Yeni parola eskisinden farklı olmalıdır.';
    return checkRepeatedPassword(next, repeat);
}

/** A new password typed twice, where there is no current one (e-mailed link). */
export function checkRepeatedPassword(next: string, repeat: string): string | null {
    if (!next) return 'Yeni parola zorunludur.';
    if (next.length < PASSWORD_MIN_LENGTH) return `Parola en az ${PASSWORD_MIN_LENGTH} karakter olmalıdır.`;
    return next === repeat ? null : 'Yeni parolalar aynı değil.';
}

/** The one message of a page that shows errors itself: a field's, then the API's own (500 never carries details). */
export function formErrorMessage(err: unknown, fallback: string): string {
    if (err instanceof HttpErrorResponse && err.status === 0) {
        return 'Sunucuya ulaşılamıyor.';
    }
    const problem = problemOf(err);
    return Object.values(fieldErrorsOf(err))[0]?.[0] ?? ((problem?.status !== 500 && problem?.detail) || fallback);
}

/**
 * A temporary password for the administrator to pass on (16 characters, no look-alikes such as 0/O, 1/l).
 * The user changes it at the first sign-in.
 */
export function generateTemporaryPassword(length = 16): string {
    const alphabet = 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789';
    const values = new Uint32Array(length);
    crypto.getRandomValues(values);
    return Array.from(values, v => alphabet[v % alphabet.length]).join('');
}
