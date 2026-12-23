import { HttpErrorResponse } from '@angular/common/http';
import { checkNewPassword, checkRepeatedPassword, formErrorMessage } from './password';

describe('password rules', () => {
  it('asks for a long password typed twice the same', () => {
    expect(checkRepeatedPassword('', '')).toBe('Yeni parola zorunludur.');
    expect(checkRepeatedPassword('kisa', 'kisa')).toBe('Parola en az 12 karakter olmalıdır.');
    expect(checkRepeatedPassword('Uzun-Parola-1', 'Uzun-Parola-2')).toBe('Yeni parolalar aynı değil.');
    expect(checkRepeatedPassword('Uzun-Parola-1', 'Uzun-Parola-1')).toBeNull();
  });

  it('also refuses the current password as the new one', () => {
    expect(checkNewPassword('Uzun-Parola-1', 'Uzun-Parola-1', 'Uzun-Parola-1')).toBe('Yeni parola eskisinden farklı olmalıdır.');
  });

  it('shows the API message, but never one of a server error', () => {
    const answer = (status: number) => new HttpErrorResponse({ status, error: { status, detail: 'Bağlantı geçersiz.' } });

    expect(formErrorMessage(answer(400), 'Olmadı.')).toBe('Bağlantı geçersiz.');
    expect(formErrorMessage(answer(500), 'Olmadı.')).toBe('Olmadı.');
  });
});
