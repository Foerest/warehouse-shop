import { expect, test } from '@playwright/test';
import { JWT, logIn, signInAtKeycloak } from './auth';

test('anonymous users browse, log in at Keycloak and land back on the same page', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByTestId('warehouse-list')).toBeVisible();

  await page.getByTestId('warehouse-wh-krk-01').click();
  await expect(page).toHaveURL(/\/warehouses\/wh-krk-01$/);
  await page.getByTestId('login-to-buy').click();

  await signInAtKeycloak(page, 'alice');

  await expect(page).toHaveURL(/^http:\/\/app\.localhost:5080\/warehouses\/wh-krk-01$/);
  await expect(page.getByTestId('signed-in-as')).toContainText('Alice');
  await expect(page.getByTestId('buy')).toBeVisible();
});

test('tokens never reach the browser, and API calls need the anti-forgery header', async ({ page, context, baseURL }) => {
  const sameOriginBodies: string[] = [];
  page.on('response', async (response) => {
    if (response.url().startsWith(baseURL!)) {
      sameOriginBodies.push(await response.text().catch(() => ''));
    }
  });

  await logIn(page, 'alice');
  await page.goto('/purchases');
  await page.goto('/warehouses/wh-krk-01');
  await expect(page.getByTestId('buy')).toBeVisible();

  // Nothing token-like in JavaScript-visible storage or in any response the app received.
  expect(await page.evaluate(() => document.cookie)).toBe('');
  expect(await page.evaluate(() => localStorage.length + sessionStorage.length)).toBe(0);
  for (const body of sameOriginBodies) {
    expect(body).not.toMatch(JWT);
  }

  // The session cookie is HttpOnly (invisible to scripts above), Secure, SameSite=Strict, and only a key.
  const session = (await context.cookies()).find((c) => c.name === '__Host-wh-session');
  expect(session).toMatchObject({ httpOnly: true, secure: true, sameSite: 'Strict', path: '/' });
  expect(session!.value).not.toMatch(JWT);

  // Same cookie, but without the X-CSRF header the BFF refuses the call.
  const withoutHeader = await page.evaluate(async () => (await fetch('/api/v1/purchases/me')).status);
  const withHeader = await page.evaluate(async () => (await fetch('/api/v1/purchases/me', { headers: { 'X-CSRF': '1' } })).status);
  expect(withoutHeader).toBe(400);
  expect(withHeader).toBe(200);
});

test('a signed-in user buys a vehicle and finds it in their purchases', async ({ page }) => {
  // The purchases page is guarded: it sends the user to log in and back.
  await page.goto('/purchases');
  await signInAtKeycloak(page, 'bob');
  await expect(page).toHaveURL(/\/purchases$/);

  await page.goto('/warehouses/wh-gdn-01');
  // Pin the row by id: "first available" would move to the next vehicle once this one is sold.
  const firstAvailable = page.locator('tr[data-testid^="vehicle-"]').filter({ has: page.locator('input:not([disabled])') }).first();
  const row = page.getByTestId((await firstAvailable.getAttribute('data-testid'))!);
  const vehicleName = (await row.locator('td').nth(1).innerText()).trim();
  await row.locator('input').check();
  await page.getByTestId('buy').click();

  await expect(page.getByTestId('message')).toContainText('Bought 1 vehicle');
  await expect(row).toContainText('Sold');

  await page.getByTestId('nav-purchases').click();
  await expect(page.getByTestId('purchases')).toContainText(vehicleName);
});

test('buying from a stale page is refused with a clear message (ETag / If-Match)', async ({ browser }) => {
  const aliceContext = await browser.newContext();
  const bobContext = await browser.newContext();
  const alice = await aliceContext.newPage();
  const bob = await bobContext.newPage();
  await logIn(alice, 'alice', '/warehouses/wh-waw-01');
  await logIn(bob, 'bob', '/warehouses/wh-waw-01');

  await expect(alice).toHaveURL(/\/warehouses\/wh-waw-01$/);
  await expect(bob).toHaveURL(/\/warehouses\/wh-waw-01$/);

  // Both see the same version of the warehouse. Alice buys one vehicle...
  const available = (page: typeof alice) =>
    page.locator('tr[data-testid^="vehicle-"]').filter({ has: page.locator('input:not([disabled])') });
  await available(alice).first().locator('input').check();
  await alice.getByTestId('buy').click();
  await expect(alice.getByTestId('message')).toContainText('Bought 1 vehicle');

  // ...then Bob, still looking at the old version, tries to buy a different one.
  await available(bob).nth(1).locator('input').check();
  await bob.getByTestId('buy').click();

  await expect(bob.getByTestId('message')).toContainText('changed while you were looking at it');
  await aliceContext.close();
  await bobContext.close();
});

test('logout ends the app session and the Keycloak session', async ({ page }) => {
  await logIn(page, 'alice');

  await page.getByTestId('logout').click();

  await expect(page.getByTestId('login')).toBeVisible();
  const status = await page.evaluate(async () => (await fetch('/bff/user', { headers: { 'X-CSRF': '1' } })).status);
  expect(status).toBe(401);

  // Logging in again shows the Keycloak form instead of silently reusing the old single sign-on session.
  await page.getByTestId('login').click();
  await expect(page.locator('#username')).toBeVisible();
});

test('the built app runs under its Content Security Policy without violations', async ({ page }) => {
  // Regression: Angular's critical-CSS inlining loads the stylesheet with an inline onload handler, which the
  // CSP (script-src 'self') blocks, leaving the page unstyled. Behavioural tests can't see that, so check here.
  const violations: string[] = [];
  page.on('console', (message) => {
    if (message.type() === 'error' && /Content Security Policy/i.test(message.text())) {
      violations.push(message.text());
    }
  });

  await page.goto('/warehouses');
  await expect(page.getByTestId('warehouse-list')).toBeVisible();

  const loginButtonBackground = await page.getByTestId('login').evaluate((el) => getComputedStyle(el).backgroundColor);
  expect(loginButtonBackground).toBe('rgb(36, 87, 197)'); // --accent from styles.scss
  expect(violations).toEqual([]);
});
