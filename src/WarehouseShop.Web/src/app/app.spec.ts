import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { AuthService } from './core/auth.service';
import { bffInterceptor } from './core/bff.interceptor';
import { NAVIGATE_TO } from './core/navigation';

describe('App', () => {
  async function render(user: object | null): Promise<HTMLElement> {
    TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([bffInterceptor])),
        provideHttpClientTesting(),
        { provide: NAVIGATE_TO, useValue: vi.fn() },
      ],
    });
    const load = TestBed.inject(AuthService).load();
    TestBed.inject(HttpTestingController)
      .expectOne('/bff/user')
      .flush(user, user ? {} : { status: 401, statusText: 'Unauthorized' });
    await load;

    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    return fixture.nativeElement as HTMLElement;
  }

  it('offers login when signed out', async () => {
    const page = await render(null);

    expect(page.querySelector('[data-testid="login"]')).not.toBeNull();
    expect(page.querySelector('[data-testid="nav-purchases"]')).toBeNull();
  });

  it('shows the user, their purchases link and logout when signed in', async () => {
    const page = await render({ subject: 's', userName: 'alice', displayName: 'Alice Demo', email: null, logoutUrl: '/bff/logout?sid=1' });

    expect(page.querySelector('[data-testid="signed-in-as"]')!.textContent).toContain('Alice Demo');
    expect(page.querySelector('[data-testid="nav-purchases"]')).not.toBeNull();
    expect(page.querySelector('[data-testid="logout"]')).not.toBeNull();
  });
});
