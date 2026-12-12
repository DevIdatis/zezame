import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { testProviders } from '../../../../../../testing/test-providers';
import { BirthdaySettings, birthdayLabel } from './birthday-settings';

describe('Cumpleaños en Ajustes (BL-38)', () => {
  let http: HttpTestingController;
  const url = (r: { url: string }) => r.url.endsWith('/users/me/birthday');

  function render(saved: { month: number | null; day: number | null } = { month: null, day: null }) {
    TestBed.configureTestingModule({ providers: [...testProviders] });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(BirthdaySettings);
    fixture.detectChanges();
    http.expectOne(url).flush({ ...saved, consentAt: saved.month ? '2026-01-01T00:00:00Z' : null });
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const button = (text: string) =>
      Array.from(el.querySelectorAll('button')).find((b) => (b.getAttribute('aria-label') ?? b.textContent!).includes(text));
    return { fixture, el, button, component: fixture.componentInstance };
  }

  afterEach(() => http.verify());

  it('no deja guardar sin aceptar que lo vea la organización', () => {
    const { fixture, el, button, component } = render();
    component.setMonth('3');
    component.day.set('7');
    fixture.detectChanges();
    expect(button('Guardar cumpleaños')!.disabled).toBeTrue();
    expect(button('Quitar')).toBeUndefined();

    el.querySelector<HTMLInputElement>('input[type="checkbox"]')!.click();
    fixture.detectChanges();
    button('Guardar cumpleaños')!.click();
    const req = http.expectOne((r) => url(r) && r.method === 'PUT');
    expect(req.request.body).toEqual({ month: 3, day: 7, consent: true });
    req.flush({ month: 3, day: 7, consentAt: '2026-12-10T10:00:00Z' });
    fixture.detectChanges();
    expect(el.querySelector('[role="status"]')!.textContent).toContain('el 7 de marzo');
    expect(button('Quitar mi cumpleaños')).toBeDefined();
    // Guardado y sin cambios: ni botón de guardar ni casilla.
    expect(button('Guardar cumpleaños')).toBeUndefined();
    expect(el.querySelector('input[type="checkbox"]')).toBeNull();
  });

  it('ajusta el día al cambiar a un mes más corto y permite el 29 de febrero', () => {
    const { component } = render();
    component.setMonth('1');
    component.day.set('31');
    component.setMonth('4');
    expect(component.day()).toBe('30');
    component.setMonth('2');
    expect(component.day()).toBe('29');
    expect(component.dayOptions().length).toBe(29);
  });

  it('se puede quitar y deja de verse', () => {
    const { fixture, el, button, component } = render({ month: 12, day: 24 });
    expect(component.consent()).toBeTrue();
    button('Quitar mi cumpleaños')!.click();
    http.expectOne((r) => url(r) && r.method === 'DELETE').flush(null);
    fixture.detectChanges();
    expect(component.month()).toBe('');
    expect(component.consent()).toBeFalse();
    expect(el.querySelector('[role="status"]')!.textContent).toContain('ya no lo ve');
  });
});

// Sin componente ni HTTP: fuera del bloque anterior, cuyo afterEach verifica las peticiones.
describe('birthdayLabel (BL-38)', () => {
  it('escribe la fecha en español', () => {
    expect(birthdayLabel(2, 29)).toBe('29 de febrero');
  });
});
