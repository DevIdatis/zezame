import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { testProviders } from '../../../../testing/test-providers';
import { LinkedOrganization } from '../../../core/models';
import { OrganizationSwitcher } from './organization-switcher';

const current: LinkedOrganization = {
  organizationId: 'o1',
  organizationName: 'Gestoría Núñez',
  role: 'Owner',
  current: true,
  twoFactor: false,
};
const other: LinkedOrganization = {
  organizationId: 'o2',
  organizationName: 'Cliente Peñalver',
  role: 'Employee',
  current: false,
  twoFactor: false,
};

describe('Selector de organización (BL-37)', () => {
  let http: HttpTestingController;

  async function render(list: LinkedOrganization[], variant: 'bar' | 'menu' = 'bar') {
    TestBed.configureTestingModule({ providers: [...testProviders] });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(OrganizationSwitcher);
    fixture.componentRef.setInput('current', 'Gestoría Núñez');
    fixture.componentRef.setInput('variant', variant);
    fixture.detectChanges();
    await fixture.whenStable();
    http.expectOne((r) => r.url.endsWith('/users/me/organizations')).flush(list);
    fixture.detectChanges();
    const component = fixture.componentInstance;
    const reload = spyOn(component as unknown as { reload: () => void }, 'reload');
    const el = fixture.nativeElement as HTMLElement;
    const button = (text: string) =>
      Array.from(el.querySelectorAll('button')).find((b) => (b.getAttribute('aria-label') ?? b.textContent)!.includes(text));
    return { fixture, el, component, reload, button };
  }

  it('con una sola organización solo muestra su nombre', async () => {
    const { el } = await render([current]);
    expect(el.textContent).toContain('Gestoría Núñez');
    expect(el.querySelector('button')).toBeNull();
  });

  it('en el menú móvil no ocupa sitio si no hay otras organizaciones', async () => {
    const { el } = await render([current], 'menu');
    expect(el.textContent!.trim()).toBe('');
  });

  it('cambia a otra organización y recarga la app', async () => {
    const { fixture, el, reload, button } = await render([current, other]);
    const toggle = button('Cambiar de organización')!;
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    toggle.click();
    fixture.detectChanges();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(el.querySelector('[aria-current="true"]')!.textContent).toContain('Gestoría Núñez');

    button('Cambiar a Cliente Peñalver (Empleado)')!.click();
    const req = http.expectOne((r) => r.url.endsWith('/auth/switch-organization'));
    expect(req.request.body).toEqual({ organizationId: 'o2' });
    req.flush({ token: 'jwt', expires: '2026-12-10T12:00:00Z', user: null });
    expect(reload).toHaveBeenCalled();
  });

  it('si la otra cuenta tiene verificación en dos pasos pide su código', async () => {
    const { fixture, el, component, reload, button } = await render([current, { ...other, twoFactor: true }], 'menu');
    button('Cambiar a Cliente Peñalver')!.click();
    http.expectOne((r) => r.url.endsWith('/auth/switch-organization')).flush({ twoFactorRequired: true, challenge: 'reto' });
    fixture.detectChanges();
    expect(reload).not.toHaveBeenCalled();
    expect(el.textContent).toContain('Código de verificación de Cliente Peñalver');

    component.code = '123456';
    component.submitCode();
    const req = http.expectOne((r) => r.url.endsWith('/auth/login/2fa'));
    expect(req.request.body).toEqual({ challenge: 'reto', code: '123456' });
    req.flush({ token: 'jwt', expires: '2026-12-10T12:00:00Z', user: null });
    expect(reload).toHaveBeenCalled();
  });

  it('explica el error y no recarga', async () => {
    const { fixture, el, reload, button } = await render([current, other], 'menu');
    button('Cambiar a Cliente Peñalver')!.click();
    http
      .expectOne((r) => r.url.endsWith('/auth/switch-organization'))
      .flush({ message: 'La organización está desactivada' }, { status: 401, statusText: 'Unauthorized' });
    // El 401 intenta renovar la sesión una vez; si tampoco hay sesión, se muestra el error.
    http.match((r) => r.url.endsWith('/auth/refresh')).forEach((r) => r.flush({}, { status: 401, statusText: 'Unauthorized' }));
    fixture.detectChanges();
    expect(reload).not.toHaveBeenCalled();
    expect(el.querySelector('[role="alert"]')!.textContent).toContain('desactivada');
  });
});
