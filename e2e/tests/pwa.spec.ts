import { expect, test } from '@playwright/test';
import { loginViaUi, registerViaApi } from './helpers';

/**
 * BL-39: Zezame se puede instalar como app y avisa cuando no hay conexión.
 * Con `ng serve` el service worker está apagado (ver core/pwa.ts): se activa a propósito.
 */
test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem('zezame:pwa-dev', '1'));
});

test('es instalable: manifiesto, iconos y service worker', async ({ page, request }) => {
  await page.goto('/main');
  const href = await page.locator('link[rel="manifest"]').getAttribute('href');
  expect(href).toBeTruthy();

  const manifest = await (await request.get(new URL(href!, page.url()).toString())).json();
  expect(manifest).toMatchObject({ lang: 'es', display: 'standalone', start_url: '/dashboard', short_name: 'Zezame' });
  for (const icon of manifest.icons as { src: string; sizes: string }[]) {
    const res = await request.get(new URL(icon.src, page.url()).toString());
    expect(res.status(), icon.src).toBe(200);
    expect(res.headers()['content-type']).toContain('image/png');
  }
  expect((manifest.icons as { purpose: string }[]).some((i) => i.purpose === 'maskable')).toBeTruthy();

  const scope = await page.evaluate(async () => (await navigator.serviceWorker.ready).scope);
  expect(new URL(scope).pathname).toBe('/');
});

test('sin conexión muestra una página propia y un aviso en el panel', async ({ page, context, request }) => {
  const account = await registerViaApi(request, 'Lucía Peñalver');
  await page.goto('/main');
  await page.evaluate(async () => navigator.serviceWorker.ready);
  await page.reload(); // ahora la página la controla el service worker
  await loginViaUi(page, account.email);
  await expect(page).toHaveURL(/\/dashboard/);

  // En el panel: aviso al perder la conexión, que desaparece al recuperarla.
  await context.setOffline(true);
  const banner = page.getByText('Sin conexión.', { exact: false });
  await expect(banner).toBeVisible();
  await context.setOffline(false);
  await expect(banner).toBeHidden();

  // Abrir una página sin red: la página «Sin conexión» en vez del error del navegador.
  await context.setOffline(true);
  await page.goto('/dashboard/reports').catch(() => undefined);
  await expect(page.getByRole('heading', { name: 'Sin conexión' })).toBeVisible();
  await expect(page.getByRole('link', { name: 'Reintentar' })).toHaveAttribute('href', '/dashboard');
  await context.setOffline(false);
});
