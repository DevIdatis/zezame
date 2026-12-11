import { expect, test } from '@playwright/test';
import { loginViaUi, PASSWORD, uniqueEmail } from './helpers';

/** Onboarding: una organización nueva se da de alta sola y entra en su panel. */
test('alta de una organización desde la web pública y vuelta a entrar', async ({ page }) => {
  const email = uniqueEmail('alta');
  const organization = `Fundación Ñandú ${Date.now() % 100000}`;

  await page.goto('/main');
  await page.getByRole('button', { name: 'Empezar gratis' }).first().click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Nombre completo').fill('Íñigo Ramírez Güell');
  await dialog.getByLabel('Nombre de la organización').fill(organization);
  await dialog.getByLabel('Email').fill(email);
  await dialog.getByLabel('Contraseña', { exact: true }).fill(PASSWORD);
  await dialog.getByLabel('Repite la contraseña').fill(PASSWORD);
  await dialog.getByRole('button', { name: /Crear cuenta/ }).click();

  // Entra en el panel con su nombre y su organización (tildes y eñes intactas).
  await expect(page).toHaveURL(/\/dashboard/);
  await expect(page.getByRole('heading', { name: /¡Hola, Íñigo!/ })).toBeVisible();
  await expect(page.getByRole('heading', { name: organization })).toBeVisible();
  await expect(page.getByText('Propietario').first()).toBeVisible();

  // Puede navegar por las secciones principales.
  for (const section of ['Proyectos', 'Calendario', 'Reportes', 'Equipo', 'Ajustes']) {
    await page.getByRole('navigation').getByText(section, { exact: true }).click();
    await expect(page.getByRole('heading', { name: section, exact: true }).first()).toBeVisible();
  }

  // Cierra sesión y vuelve a entrar con sus credenciales.
  await page.getByRole('button', { name: 'Cerrar sesión' }).click();
  await expect(page).toHaveURL(/\/main/);
  await loginViaUi(page, email);
  await expect(page.getByRole('heading', { name: /¡Hola, Íñigo!/ })).toBeVisible();
});

// BL-37: con la misma contraseña se crea otra organización enlazada (organizations.spec.ts);
// con otra, se explica que hace falta la que ya usa y no se entra.
test('el registro con un email ya registrado pide la contraseña que ya usa', async ({ page, request }) => {
  const email = uniqueEmail('dup');
  const first = await request.post(`${process.env.E2E_API ?? 'https://localhost:7107'}/api/auth/register`, {
    data: { email, password: PASSWORD, fullName: 'Primera', organizationName: 'Primera org' },
    ignoreHTTPSErrors: true,
  });
  expect(first.status()).toBe(200);

  await page.goto('/main');
  await page.getByRole('button', { name: 'Empezar gratis' }).first().click();
  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Nombre completo').fill('Segunda');
  await dialog.getByLabel('Nombre de la organización').fill('Segunda org');
  await dialog.getByLabel('Email').fill(email);
  const other = `Otra-${PASSWORD}`;
  await dialog.getByLabel('Contraseña', { exact: true }).fill(other);
  await dialog.getByLabel('Repite la contraseña').fill(other);
  await dialog.getByRole('button', { name: /Crear cuenta/ }).click();

  await expect(page.getByText('Ese email ya tiene cuenta en Zezame', { exact: false })).toBeVisible();
  await expect(page).not.toHaveURL(/\/dashboard/);
});
