import { expect, Page } from '@playwright/test';
import { readFileSync } from 'node:fs';
import { join } from 'node:path';

// Demo users come from the Keycloak realm the stack imports, so their passwords live in one place only.
const realm = JSON.parse(readFileSync(join(__dirname, '../../deploy/keycloak/warehouse-shop-realm.json'), 'utf8')) as {
  users: { username: string; credentials: { value: string }[] }[];
};

export function passwordOf(username: string): string {
  const user = realm.users.find((u) => u.username === username);
  if (!user) {
    throw new Error(`No demo user '${username}' in the realm file.`);
  }
  return user.credentials[0].value;
}

/** Completes the Keycloak login form the app redirected to. */
export async function signInAtKeycloak(page: Page, username: string): Promise<void> {
  await expect(page).toHaveURL(/^http:\/\/auth\.localhost:8180\/realms\/warehouse-shop\//);
  await page.locator('#username').fill(username);
  await page.locator('#password').fill(passwordOf(username));
  await page.locator('#kc-login').click();
}

/** Logs in from the app's header on `startAt`; the app brings the user back to that page. */
export async function logIn(page: Page, username: string, startAt = '/'): Promise<void> {
  await page.goto(startAt);
  await page.getByTestId('login').click();
  await signInAtKeycloak(page, username);
  await expect(page.getByTestId('signed-in-as')).toBeVisible();
}

export const JWT = /eyJ[\w-]+\.eyJ[\w-]+\.[\w-]+/;
