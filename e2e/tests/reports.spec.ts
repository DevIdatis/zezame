import { expect, test } from '@playwright/test';
import { apiPost, loginViaUi, registerViaApi } from './helpers';

/**
 * Informes: el escenario de cálculo de la auditoría (trabajo de noviembre de 2026) se ve en la
 * interfaz con el resultado conocido, en hora de Madrid y en horas y minutos.
 */
test('informe por persona y fechas muestra el resultado conocido y exporta a Excel', async ({ page, request }) => {
  const account = await registerViaApi(request, 'José Núñez');
  for (const [startTime, endTime] of [
    ['2026-11-02T08:00:00Z', '2026-11-02T12:00:00Z'], // 240
    ['2026-11-02T12:30:00Z', '2026-11-02T14:30:00Z'], // 120
    ['2026-11-03T07:00:00Z', '2026-11-03T10:15:00Z'], // 195
    ['2026-11-10T23:30:00Z', '2026-11-11T01:30:00Z'], // 120 → día 11 en Madrid
  ]) {
    await apiPost(request, account, '/timeEntries/createManual', { startTime, endTime, description: 'Escenario E2E' });
  }

  await loginViaUi(page, account.email);
  await page.goto('/dashboard/reports/detail');
  // Campo de fecha propio (BL-27): se escribe dd/mm/aaaa y se confirma con Intro.
  await page.getByLabel('Desde').fill('01/11/2026');
  await page.getByLabel('Desde').press('Enter');
  await page.getByLabel('Hasta').fill('30/11/2026');
  await page.getByLabel('Hasta').press('Enter');

  // 675 min = 11:15 en 3 días; media 3:45.
  const main = page.getByRole('main');
  await expect(main.getByText('Europe/Madrid')).toBeVisible();
  await expect(main.getByText('11:15').first()).toBeVisible();
  await expect(main.getByText('3:45').first()).toBeVisible();
  const rows = main.getByRole('row');
  await expect(rows.filter({ hasText: '02/11/2026' })).toContainText('6:00');
  await expect(rows.filter({ hasText: '03/11/2026' })).toContainText('3:15');
  await expect(rows.filter({ hasText: '11/11/2026' })).toContainText('2:00');
  await expect(rows.filter({ hasText: '10/11/2026' })).toHaveCount(0);

  // Exporta el mismo informe a Excel.
  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Exportar Excel' }).click();
  expect((await download).suggestedFilename()).toMatch(/\.xlsx$/);
});

test('el resumen mensual de Reportes cuenta solo el trabajo', async ({ page, request }) => {
  const account = await registerViaApi(request, 'Ana Muñoz');
  // Hora y media que acaba hace 30 min: siempre en el pasado y en el mes en curso
  // (salvo en las dos primeras horas del día 1, en hora de Madrid).
  const end = new Date(Date.now() - 30 * 60_000);
  const start = new Date(end.getTime() - 90 * 60_000);
  await apiPost(request, account, '/timeEntries/createManual', {
    startTime: start.toISOString(), endTime: end.toISOString(), description: 'Hora y media',
  });

  await loginViaUi(page, account.email);
  await page.goto('/dashboard/reports');
  const card = page.getByRole('main').getByText('Horas trabajadas', { exact: true }).locator('..');
  await expect(card).toContainText('1:30');
});
