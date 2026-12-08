import { DOCUMENT, inject, InjectionToken } from '@angular/core';

/**
 * Full-page navigation. Login and logout must leave the SPA (to the BFF, then Keycloak), so they can't use
 * the Angular router. A token instead of `location.assign` directly keeps it replaceable in tests.
 */
export const NAVIGATE_TO = new InjectionToken<(url: string) => void>('NAVIGATE_TO', {
  providedIn: 'root',
  factory: () => {
    const document = inject(DOCUMENT);
    return (url: string) => document.location.assign(url);
  },
});
