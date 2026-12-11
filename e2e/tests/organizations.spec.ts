import { expect, test } from '@playwright/test';
import { randomUUID } from 'node:crypto';
import { API, PASSWORD, registerViaApi } from './helpers';

/**
 * BL-37: el mismo email con cuenta en dos organizaciones. Al entrar elige en cuál, y desde el
 * panel cambia a la otra sin volver a escribir la contraseña.
 */
test('elige organización al entrar y cambia desde el panel', async ({ page, request }) => {
  const first = await registerViaApi(request, 'Íñigo Ramírez');
  // Crear otra organización con el mismo email exige la contraseña que ya usa.
  const secondName = `Gestoría Núñez ${randomUUID().slice(0, 6)}`;
  const res = await request.post(`${API}/auth/register`, {
    data: { email: first.email, password: PASSWORD, fullName: first.fullName, organizationName: secondName },
    ignoreHTTPSErrors: true,
  });
  expect(res.status(), await res.text()).toBe(200);

  await page.goto('/main');
  await page.getByRole('button', { name: 'Iniciar sesión', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: 'Iniciar sesión' });
  await dialog.getByLabel('Email').fill(first.email);
  await dialog.getByLabel('Contraseña', { exact: true }).fill(PASSWORD);
  await dialog.getByRole('button', { name: /Iniciar sesión/ }).last().click();

  await expect(dialog.getByText('¿En qué organización entras?')).toBeVisible();
  await expect(page).not.toHaveURL(/\/dashboard/);
  await dialog.getByRole('button', { name: new RegExp(first.organizationName) }).click();
  await expect(page).toHaveURL(/\/dashboard/);

  const switcher = page.getByRole('button', { name: /Cambiar de organización/ });
  await expect(switcher).toContainText(first.organizationName);
  await switcher.click();
  await page.getByRole('button', { name: `Cambiar a ${secondName} (Propietario)` }).click();

  // Recarga en la otra organización: su nombre en la barra y la anterior en la lista.
  await expect(page.getByRole('button', { name: /Cambiar de organización/ })).toContainText(secondName);
  await page.getByRole('button', { name: /Cambiar de organización/ }).click();
  await expect(page.getByRole('button', { name: `Cambiar a ${first.organizationName} (Propietario)` })).toBeVisible();
});
