import { defineConfig, devices } from '@playwright/test';

// Runs against the docker compose stack (see ../docker-compose.yml).
// On the host, *.localhost resolves to 127.0.0.1. Inside Docker (E2E_DOCKER=1, used in CI), Chromium maps the
// public names to the compose services, so URLs, cookies and redirects are exactly what a user's browser sees.
const inDocker = process.env['E2E_DOCKER'] === '1';

export default defineConfig({
  testDir: './tests',
  timeout: 60_000,
  // The tests share one Cosmos dataset and buy vehicles from it.
  workers: 1,
  retries: process.env['CI'] ? 1 : 0,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    ...devices['Desktop Chrome'],
    baseURL: process.env['E2E_BASE_URL'] ?? 'http://app.localhost:5080',
    trace: 'retain-on-failure',
    launchOptions: inDocker
      ? { args: ['--host-resolver-rules=MAP app.localhost bff, MAP auth.localhost keycloak'] }
      : {},
  },
});
