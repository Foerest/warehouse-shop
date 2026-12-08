import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AuthService } from './auth.service';
import { bffInterceptor } from './bff.interceptor';
import { NAVIGATE_TO } from './navigation';

describe('AuthService', () => {
  let auth: AuthService;
  let backend: HttpTestingController;
  let navigateTo: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    navigateTo = vi.fn();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([bffInterceptor])),
        provideHttpClientTesting(),
        { provide: NAVIGATE_TO, useValue: navigateTo },
      ],
    });
    auth = TestBed.inject(AuthService);
    backend = TestBed.inject(HttpTestingController);
  });

  it('is signed out when the BFF answers 401', async () => {
    const load = auth.load();
    backend.expectOne('/bff/user').flush(null, { status: 401, statusText: 'Unauthorized' });
    await load;

    expect(auth.user()).toBeNull();
    expect(auth.isSignedIn()).toBe(false);
  });

  it('knows the user the BFF reports', async () => {
    const load = auth.load();
    backend.expectOne('/bff/user').flush({
      subject: 'sub-1',
      userName: 'alice',
      displayName: 'Alice Demo',
      email: 'alice@warehouse-shop.test',
      logoutUrl: '/bff/logout?sid=abc',
    });
    await load;

    expect(auth.user()?.displayName).toBe('Alice Demo');
  });

  it('logs in through the BFF and comes back to the page', () => {
    auth.login('/warehouses/wh-krk-01');
    expect(navigateTo).toHaveBeenCalledWith('/bff/login?returnUrl=%2Fwarehouses%2Fwh-krk-01');
  });

  it('logs out with the session-bound logout URL', async () => {
    const load = auth.load();
    backend.expectOne('/bff/user').flush({ subject: 's', userName: 'alice', displayName: null, email: null, logoutUrl: '/bff/logout?sid=abc' });
    await load;

    auth.logout();

    expect(navigateTo).toHaveBeenCalledWith('/bff/logout?sid=abc');
  });
});
