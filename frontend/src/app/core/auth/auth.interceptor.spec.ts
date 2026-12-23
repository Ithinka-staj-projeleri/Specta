import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';
import { SET_PASSWORD_URL } from './password-link.service';

describe('authInterceptor', () => {
  it('sends the token to the API, but not with the requests open to everyone', () => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([authInterceptor])), provideHttpClientTesting(),
        { provide: AuthService, useValue: { token: () => 'eski' } },
      ],
    });
    const client = TestBed.inject(HttpClient);
    const http = TestBed.inject(HttpTestingController);

    client.get('/api/v1/projects').subscribe();
    client.post(SET_PASSWORD_URL, {}).subscribe();

    expect(http.expectOne('/api/v1/projects').request.headers.get('Authorization')).toBe('Bearer eski');
    expect(http.expectOne(SET_PASSWORD_URL).request.headers.has('Authorization')).toBe(false);
  });
});
