import { APIRequestContext, expect, Page } from '@playwright/test';
import { randomUUID } from 'node:crypto';

export const API = `${process.env.E2E_API ?? 'https://localhost:7107'}/api`;

/** Contraseña de prueba generada en cada ejecución (nunca una real ni guardada en el repo). */
export const PASSWORD = process.env.E2E_PASSWORD ?? `E2e-${randomUUID().slice(0, 8)}Aa1`;

export interface Account {
  email: string;
  fullName: string;
  organizationName: string;
  accessToken: string;
}

export function uniqueEmail(prefix: string): string {
  return `${prefix}-${randomUUID().slice(0, 8)}@e2e.zezame.test`;
}

/** Alta de una organización por la API (para preparar datos sin pasar por la interfaz). */
export async function registerViaApi(request: APIRequestContext, fullName: string): Promise<Account> {
  const account = { email: uniqueEmail('owner'), fullName, organizationName: `Org E2E ${randomUUID().slice(0, 6)}` };
  const res = await request.post(`${API}/auth/register`, {
    data: { ...account, password: PASSWORD },
    ignoreHTTPSErrors: true,
  });
  expect(res.status(), await res.text()).toBe(200);
  const body = await res.json();
  expect(body.token).toContain('.');
  return { ...account, accessToken: body.token };
}

export async function apiPost(request: APIRequestContext, account: Account, path: string, data: unknown) {
  const res = await request.post(`${API}${path}`, {
    data,
    headers: { Authorization: `Bearer ${account.accessToken}` },
    ignoreHTTPSErrors: true,
  });
  expect(res.ok(), await res.text()).toBeTruthy();
  return res.json();
}

export async function apiGet(request: APIRequestContext, account: Account, path: string) {
  const res = await request.get(`${API}${path}`, {
    headers: { Authorization: `Bearer ${account.accessToken}` },
    ignoreHTTPSErrors: true,
  });
  expect(res.ok(), await res.text()).toBeTruthy();
  return res.json();
}

/** Inicio de sesión por la interfaz: el modal de la página pública. */
export async function loginViaUi(page: Page, email: string, password = PASSWORD): Promise<void> {
  await page.goto('/main');
  await page.getByRole('button', { name: 'Iniciar sesión', exact: true }).click();
  const dialog = page.getByRole('dialog', { name: 'Iniciar sesión' });
  await dialog.getByLabel('Email').fill(email);
  await dialog.getByLabel('Contraseña', { exact: true }).fill(password);
  await dialog.getByRole('button', { name: /Iniciar sesión/ }).last().click();
  await expect(page).toHaveURL(/\/dashboard/);
}
