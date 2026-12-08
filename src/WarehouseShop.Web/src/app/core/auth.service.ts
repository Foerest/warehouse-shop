import { HttpClient } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { BffUser } from './models';
import { NAVIGATE_TO } from './navigation';

/**
 * The app's whole view of authentication. It never sees a token: the BFF holds them and identifies the
 * browser by an HttpOnly cookie that JavaScript cannot read. All the app can know is who is signed in.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly navigateTo = inject(NAVIGATE_TO);
  private readonly currentUser = signal<BffUser | null>(null);

  readonly user = this.currentUser.asReadonly();
  readonly isSignedIn = computed(() => this.currentUser() !== null);

  /** Asks the BFF who is signed in (401 means nobody). Runs once at startup. */
  async load(): Promise<void> {
    try {
      this.currentUser.set(await firstValueFrom(this.http.get<BffUser>('/bff/user')));
    } catch {
      this.currentUser.set(null);
    }
  }

  /** Leaves the app for the BFF, which redirects to Keycloak and back to `returnUrl`. */
  login(returnUrl: string): void {
    this.navigateTo(`/bff/login?returnUrl=${encodeURIComponent(returnUrl)}`);
  }

  logout(): void {
    const user = this.currentUser();
    if (user) {
      this.navigateTo(user.logoutUrl);
    }
  }

  /** Called when the API answers 401: the BFF session has ended (expired, or logged out elsewhere). */
  sessionEnded(): void {
    this.currentUser.set(null);
  }
}
