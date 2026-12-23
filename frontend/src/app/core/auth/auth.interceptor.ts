import { inject } from '@angular/core';
import { HttpInterceptorFn } from '@angular/common/http';
import { AuthService, LOGIN_URL } from './auth.service';
import { AUTH_OPTIONS_URL, FORGOT_PASSWORD_URL, PASSWORD_LINK_URL, SET_PASSWORD_URL } from './password-link.service';

/** Open to everyone. An ended session's token sent along would be refused (401) before the request is even read. */
const ANONYMOUS_URLS = [LOGIN_URL, AUTH_OPTIONS_URL, FORGOT_PASSWORD_URL, PASSWORD_LINK_URL, SET_PASSWORD_URL];

export const authInterceptor: HttpInterceptorFn = (req, next) => {
    const token = inject(AuthService).token();
    return next(token && !ANONYMOUS_URLS.includes(req.url) ? req.clone({ setHeaders: { Authorization: `Bearer ${token}` } }) : req);
};
