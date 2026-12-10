import { defineConfig, devices } from '@playwright/test';

/**
 * Pruebas E2E de Zezame (BL-25). Necesitan una base PostgreSQL VACÍA Y DE PRUEBAS
 * (ConnectionStrings__Default): crean organizaciones y usuarios. Ver e2e/README.md.
 *
 * Arrancan la API (perfil https, emails al log) y el frontend (ng serve) si no están ya en marcha;
 * si ya lo están (p. ej. la API que arranca el workflow de CI para api_audit.py), los reutilizan.
 */
const API = process.env.E2E_API ?? 'https://localhost:7107';
const WEB = process.env.E2E_WEB ?? 'http://localhost:4200';

export default defineConfig({
  testDir: './tests',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: false,
  workers: 1,
  retries: process.env.CI ? 1 : 0,
  forbidOnly: !!process.env.CI,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : 'list',
  use: {
    baseURL: WEB,
    // Certificado de desarrollo de la API (localhost) y fechas deterministas.
    ignoreHTTPSErrors: true,
    locale: 'es-ES',
    timezoneId: 'Europe/Madrid',
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1280, height: 800 } } }],
  webServer: [
    {
      command: 'dotnet run --project ../zezame-backend/Zezame.Api --launch-profile https',
      url: `${API}/health/live`,
      ignoreHTTPSErrors: true,
      reuseExistingServer: true,
      timeout: 180_000,
      stdout: 'pipe',
      env: {
        Email__Provider: 'Log',
        RESEND_APITOKEN: '',
        Stripe__SecretKey: '',
        Stripe__WebhookSecret: '',
        // Varias altas e inicios de sesión seguidos desde la misma IP.
        RateLimiting__AuthPermitLimit: '200',
        'Logging__LogLevel__Microsoft.EntityFrameworkCore': 'Warning',
      },
    },
    {
      command: 'npm --prefix ../zezame-frontend start',
      url: `${WEB}/main`,
      reuseExistingServer: true,
      timeout: 240_000,
    },
  ],
});
