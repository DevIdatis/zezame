import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { testProviders } from '../../../../../../testing/test-providers';
import { TwoFactorSettings } from './two-factor-settings';

describe('Verificación en dos pasos en Ajustes (BL-32)', () => {
  let http: HttpTestingController;

  function render(enabled: boolean) {
    TestBed.configureTestingModule({ providers: [...testProviders] });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(TwoFactorSettings);
    fixture.detectChanges();
    http
      .expectOne((r) => r.url.endsWith('/users/me/two-factor'))
      .flush({ enabled, enabledAt: enabled ? '2026-12-01T10:00:00Z' : null, recoveryCodesLeft: enabled ? 8 : 0 });
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const button = (text: string) => Array.from(el.querySelectorAll('button')).find((b) => b.textContent!.trim().startsWith(text))!;
    const type = (selector: string, value: string) => {
      const input = el.querySelector<HTMLInputElement>(selector)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    };
    const submit = () => el.querySelector('form')!.dispatchEvent(new Event('submit'));
    return { fixture, el, button, type, submit, cmp: fixture.componentInstance };
  }

  it('activa: contraseña, clave para la app, primer código y códigos de recuperación', () => {
    const { fixture, el, button, type, submit } = render(false);
    expect(el.textContent).toContain('Desactivada');
    button('Activar').click();
    fixture.detectChanges();

    type('#tfa-first', 'mi-contraseña');
    submit();
    const setup = http.expectOne((r) => r.url.endsWith('/two-factor/setup'));
    expect(setup.request.body).toEqual({ password: 'mi-contraseña' });
    setup.flush({ manualKey: 'ABCD EFGH IJKL MNOP QRST UVWX YZ23 4567', otpAuthUri: 'otpauth://totp/Zezame:ana?secret=X' });
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="tfa-key"]')!.textContent).toContain('ABCD EFGH');
    expect(el.querySelector('a[href^="otpauth://"]')).not.toBeNull();

    type('#tfa-first', '123456');
    submit();
    http.expectOne((r) => r.url.endsWith('/two-factor/enable')).flush({ codes: ['aaaaa-bbbbb', 'ccccc-ddddd'] });
    fixture.detectChanges();
    expect(el.querySelectorAll('[data-testid="tfa-codes"] li').length).toBe(2);

    // «Hecho» solo tras confirmar que se han guardado.
    expect(button('Hecho').disabled).toBeTrue();
    const check = el.querySelector<HTMLInputElement>('input[type="checkbox"]')!;
    check.checked = true;
    check.dispatchEvent(new Event('change'));
    fixture.detectChanges();
    button('Hecho').click();
    http.expectOne((r) => r.url.endsWith('/users/me/two-factor')).flush({ enabled: true, enabledAt: '2026-12-10T10:00:00Z', recoveryCodesLeft: 10 });
    fixture.detectChanges();
    expect(el.querySelector('[data-testid="tfa-state"]')!.textContent).toContain('te quedan 10 códigos');
    expect(el.querySelector('[data-testid="tfa-codes"]')).toBeNull();
  });

  it('un código erróneo se muestra y deja reintentar', () => {
    const { fixture, el, button, type, submit, cmp } = render(false);
    button('Activar').click();
    fixture.detectChanges();
    type('#tfa-first', 'pw');
    submit();
    http.expectOne((r) => r.url.endsWith('/two-factor/setup')).flush({ manualKey: 'ABCD', otpAuthUri: 'otpauth://x' });
    fixture.detectChanges();
    type('#tfa-first', '000000');
    submit();
    http
      .expectOne((r) => r.url.endsWith('/two-factor/enable'))
      .flush({ message: 'El código no es correcto.' }, { status: 400, statusText: 'Bad Request' });
    fixture.detectChanges();
    expect(el.querySelector('[role="alert"]')!.textContent).toContain('El código no es correcto');
    expect(cmp.step()).toBe('scan');
  });

  it('desactivar pide contraseña y código', () => {
    const { fixture, el, button, type, submit } = render(true);
    expect(el.textContent).toContain('te quedan 8 códigos');
    button('Desactivar').click();
    fixture.detectChanges();
    type('#tfa-first', 'pw');
    type('#tfa-code', '654321');
    submit();
    const req = http.expectOne((r) => r.url.endsWith('/two-factor/disable'));
    expect(req.request.body).toEqual({ password: 'pw', code: '654321' });
    req.flush(null);
    http.expectOne((r) => r.url.endsWith('/users/me/two-factor')).flush({ enabled: false, enabledAt: null, recoveryCodesLeft: 0 });
    fixture.detectChanges();
    expect(el.textContent).toContain('Desactivada');
  });
});
