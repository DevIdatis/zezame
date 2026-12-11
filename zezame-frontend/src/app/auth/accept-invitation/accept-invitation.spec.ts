import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { ActivatedRoute, Router, convertToParamMap } from '@angular/router';
import { testProviders } from '../../../testing/test-providers';
import { AcceptInvitation } from './accept-invitation';

describe('Aceptar invitación', () => {
  let http: HttpTestingController;

  function render(hasAccount: boolean) {
    TestBed.configureTestingModule({
      providers: [
        ...testProviders,
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap({ token: 'tok' }) } } },
      ],
    });
    http = TestBed.inject(HttpTestingController);
    spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
    const fixture = TestBed.createComponent(AcceptInvitation);
    fixture.detectChanges();
    http.expectOne((r) => r.url.endsWith('/auth/invitation-preview')).flush({
      organizationName: 'Cliente Peñalver',
      email: 'ana@example.test',
      role: 'Employee',
      status: 'Pending',
      expiresAt: '2026-12-17T10:00:00Z',
      hasAccount,
    });
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement, component: fixture.componentInstance };
  }

  it('sin cuenta pide nombre, contraseña segura y repetirla', () => {
    const { el, component } = render(false);
    expect(el.querySelector('#acc-name')).not.toBeNull();
    expect(el.querySelector('#acc-pass-confirm')).not.toBeNull();
    component.form.setValue({ fullName: 'Ana', password: 'corta', confirmPassword: 'corta' });
    expect(component.form.invalid).toBeTrue();
  });

  it('con cuenta en otra organización basta la contraseña actual y el nombre se conserva (BL-37)', () => {
    const { fixture, el, component } = render(true);
    expect(el.textContent).toContain('Ya tienes cuenta en Zezame con este email');
    expect(el.querySelector('#acc-name')).toBeNull();
    expect(el.querySelector('#acc-pass-confirm')).toBeNull();
    expect(el.querySelector('label[for="acc-pass"]')!.textContent).toContain('Tu contraseña de Zezame');
    expect(el.querySelector('#acc-pass')!.getAttribute('autocomplete')).toBe('current-password');

    // La contraseña que ya tenía puede ser anterior a la política actual: no se le exige aquí.
    component.form.controls.password.setValue('antigua');
    fixture.detectChanges();
    const submit = el.querySelector<HTMLButtonElement>('button[type="submit"]')!;
    expect(submit.textContent).toContain('Unirme a Cliente Peñalver');
    submit.click();
    const req = http.expectOne((r) => r.url.endsWith('/auth/accept-invitation'));
    expect(req.request.body).toEqual({ token: 'tok', fullName: null, password: 'antigua' });
  });
});
