import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { AuthService } from './auth.service';
import { bffInterceptor } from './bff.interceptor';
import { NAVIGATE_TO } from './navigation';

describe('bffInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;
  let auth: AuthService;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([bffInterceptor])),
        provideHttpClientTesting(),
        { provide: NAVIGATE_TO, useValue: vi.fn() },
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);
  });

  afterEach(() => backend.verify());

  it.each(['/api/v1/warehouses', '/bff/user'])('adds X-CSRF to same-origin %s', (url) => {
    void firstValueFrom(http.get(url));
    const request = backend.expectOne(url);
    expect(request.request.headers.get('X-CSRF')).toBe('1');
    request.flush({});
  });

  it.each(['https://elsewhere.example/api/v1/warehouses', '/assets/logo.svg'])(
    'does not add X-CSRF to %s',
    (url) => {
      void firstValueFrom(http.get(url));
      const request = backend.expectOne(url);
      expect(request.request.headers.has('X-CSRF')).toBe(false);
      request.flush({});
    },
  );

  it('never adds an Authorization header: the BFF attaches tokens server-side', () => {
    void firstValueFrom(http.get('/api/v1/purchases/me'));
    const request = backend.expectOne('/api/v1/purchases/me');
    expect(request.request.headers.has('Authorization')).toBe(false);
    request.flush([]);
  });

  it('treats a 401 from the API as the end of the session', async () => {
    const load = auth.load();
    backend.expectOne('/bff/user').flush({ subject: 's', userName: 'alice', displayName: null, email: null, logoutUrl: '/bff/logout?sid=1' });
    await load;
    expect(auth.isSignedIn()).toBe(true);

    const call = firstValueFrom(http.get('/api/v1/purchases/me')).catch(() => undefined);
    backend.expectOne('/api/v1/purchases/me').flush(null, { status: 401, statusText: 'Unauthorized' });
    await call;

    expect(auth.isSignedIn()).toBe(false);
  });
});
