import { expect, test } from '@playwright/test';
import { apiGet, loginViaUi, registerViaApi } from './helpers';

/** Temporizador: empezar, sobrevivir a una recarga, pausar, reanudar y detener; queda registrado. */
test('jornada con el temporizador: trabajo y pausa quedan registrados', async ({ page, request }) => {
  const account = await registerViaApi(request, 'Lucía Peñalver');
  await loginViaUi(page, account.email);
  await page.goto('/dashboard');

  await expect(page.getByText('Detenido')).toBeVisible();
  await page.getByRole('button', { name: 'Empezar', exact: true }).click();
  await expect(page.getByText('En marcha')).toBeVisible();

  // Recargar no para el temporizador (el estado vive en el servidor).
  await page.waitForTimeout(1500);
  await page.reload();
  await expect(page.getByText('En marcha')).toBeVisible();

  await page.getByRole('button', { name: 'Pausar' }).click();
  await expect(page.getByText('Pausado')).toBeVisible();
  await page.waitForTimeout(1500);
  await page.getByRole('button', { name: 'Reanudar' }).click();
  await expect(page.getByText('En marcha')).toBeVisible();
  await page.waitForTimeout(1500);
  await page.getByRole('button', { name: 'Detener' }).click();
  await expect(page.getByText('Detenido')).toBeVisible();

  // En el servidor: dos tramos de trabajo y una pausa, todos cerrados.
  const from = new Date(Date.now() - 3_600_000).toISOString();
  const to = new Date(Date.now() + 60_000).toISOString();
  const entries: { type: number | string; endTime: string | null }[] = await apiGet(
    request, account, `/timeEntries?from=${encodeURIComponent(from)}&to=${encodeURIComponent(to)}`);
  // EntryType: 0 = trabajo, 1 = pausa.
  const kind = (t: number | string) => (t === 1 || t === 'Break' ? 'Pausa' : 'Trabajo');
  expect(entries.map((e) => kind(e.type)).sort()).toEqual(['Pausa', 'Trabajo', 'Trabajo']);
  expect(entries.every((e) => e.endTime !== null)).toBeTruthy();

  // Tras recargar sigue detenido.
  await page.reload();
  await expect(page.getByText('Detenido')).toBeVisible();
});
