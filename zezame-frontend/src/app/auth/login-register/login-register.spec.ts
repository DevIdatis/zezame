import { testProviders } from '../../../testing/test-providers';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { NEVER } from 'rxjs';
import { AuthService } from 'services/auth.service';
import { LoginRegister } from './login-register';
import { HttpTestingController } from '@angular/common/http/testing';
import { Router } from '@angular/router';

describe('Login', () => {
  let component: LoginRegister;
  let fixture: ComponentFixture<LoginRegister>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [LoginRegister],
      providers: [...testProviders],
    }).compileComponents();

    fixture = TestBed.createComponent(LoginRegister);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  it('al registrarse exige repetir la contraseña y no la envía a la API', () => {
    component.isSignUp = true;
    component.toggleMode();
    component.toggleMode(); // vuelve a registro aplicando los validadores
    expect(component.isSignUp).toBeTrue();
    component.form.setValue({
      fullname: 'Ana Pérez',
      organizationName: 'Ñandú',
      email: 'ana@example.test',
      password: 'Valida123',
      confirmPassword: 'Valida12',
    });
    expect(component.form.invalid).toBeTrue();
    expect(component.form.errors).toEqual({ passwordMismatch: true });

    component.form.controls.confirmPassword.setValue('Valida123');
    expect(component.form.valid).toBeTrue();

    const auth = TestBed.inject(AuthService);
    const register = spyOn(auth, 'register').and.returnValue(NEVER);
    component.submit();
    expect(register).toHaveBeenCalledOnceWith({
      email: 'ana@example.test',
      password: 'Valida123',
      fullName: 'Ana Pérez',
      organizationName: 'Ñandú',
    });
  });

  it('al iniciar sesión no pide confirmación', () => {
    component.isSignUp = true;
    component.toggleMode(); // ahora es inicio de sesión
    expect(component.isSignUp).toBeFalse();
    component.form.patchValue({ email: 'ana@example.test', password: 'cualquiera' });
    expect(component.form.valid).toBeTrue();
  });

  describe('verificación en dos pasos (BL-32)', () => {
    let http: HttpTestingController;
    let navigate: jasmine.Spy;

    beforeEach(() => {
      http = TestBed.inject(HttpTestingController);
      navigate = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
      component.isOpen = true;
      component.form.patchValue({ email: 'ana@example.test', password: 'cualquiera' });
      component.submit();
      http.expectOne((r) => r.url.endsWith('/auth/login')).flush({ twoFactorRequired: true, challenge: 'reto-1' });
      fixture.detectChanges();
    });

    const el = () => fixture.nativeElement as HTMLElement;

    it('tras la contraseña pide el código sin iniciar sesión todavía', () => {
      expect(navigate).not.toHaveBeenCalled();
      expect(el().textContent).toContain('Verificación en dos pasos');
      const input = el().querySelector<HTMLInputElement>('#login-2fa-code')!;
      expect(input.getAttribute('autocomplete')).toBe('one-time-code');
      expect(el().querySelector('#auth-email')).toBeNull();
    });

    it('envía el reto con el código y entra', () => {
      component.code = '123 456';
      component.submitCode();
      const req = http.expectOne((r) => r.url.endsWith('/auth/login/2fa'));
      expect(req.request.body).toEqual({ challenge: 'reto-1', code: '123 456' });
      req.flush({ token: 'jwt', expires: '2026-12-10T12:00:00Z', user: null });
      expect(navigate).toHaveBeenCalledWith(['/dashboard']);
    });

    it('un código incorrecto se explica junto al campo y se puede reintentar', () => {
      component.code = '000000';
      component.submitCode();
      http
        .expectOne((r) => r.url.endsWith('/auth/login/2fa'))
        .flush({ message: 'El código no es correcto.' }, { status: 401, statusText: 'Unauthorized' });
      fixture.detectChanges();
      expect(el().querySelector('#login-2fa-error')!.textContent).toContain('El código no es correcto');
      expect(el().querySelector('#login-2fa-code')!.getAttribute('aria-invalid')).toBe('true');
      expect(component.challenge).toBe('reto-1');
    });

    it('permite usar un código de recuperación y volver a la contraseña', () => {
      component.toggleRecovery();
      fixture.detectChanges();
      expect(el().querySelector('label[for="login-2fa-code"]')!.textContent).toContain('Código de recuperación');
      component.backToPassword();
      fixture.detectChanges();
      expect(el().querySelector('#auth-email')).not.toBeNull();
    });
  });

  describe('varias organizaciones (BL-37)', () => {
    let http: HttpTestingController;
    let navigate: jasmine.Spy;
    const el = () => fixture.nativeElement as HTMLElement;

    beforeEach(() => {
      http = TestBed.inject(HttpTestingController);
      navigate = spyOn(TestBed.inject(Router), 'navigate').and.resolveTo(true);
      component.isOpen = true;
      component.form.patchValue({ email: 'ana@example.test', password: 'cualquiera' });
      component.submit();
      http.expectOne((r) => r.url.endsWith('/auth/login')).flush({
        organizationRequired: true,
        organizations: [
          { organizationId: 'o1', organizationName: 'Gestoría Núñez', role: 'Owner' },
          { organizationId: 'o2', organizationName: 'Cliente Peñalver', role: 'Employee' },
        ],
      });
      fixture.detectChanges();
    });

    it('pregunta en qué organización entra sin abrir sesión', () => {
      expect(navigate).not.toHaveBeenCalled();
      expect(el().textContent).toContain('¿En qué organización entras?');
      const options = Array.from(el().querySelectorAll<HTMLButtonElement>('button[id^="login-org-"]'));
      const label = (b: HTMLElement) =>
        Array.from(b.querySelectorAll('span'), (s) => s.textContent!.trim()).join(' · ');
      expect(options.map(label)).toEqual(['Gestoría Núñez · Propietario', 'Cliente Peñalver · Empleado']);
      expect(el().querySelector('#auth-email')).toBeNull();
    });

    it('repite el login con la organización elegida y entra', () => {
      el().querySelector<HTMLButtonElement>('#login-org-1')!.click();
      const req = http.expectOne((r) => r.url.endsWith('/auth/login'));
      expect(req.request.body).toEqual({ email: 'ana@example.test', password: 'cualquiera', organizationId: 'o2' });
      req.flush({ token: 'jwt', expires: '2026-12-10T12:00:00Z', user: null });
      expect(navigate).toHaveBeenCalledWith(['/dashboard']);
      expect(component.organizations).toBeNull();
    });

    it('si esa organización pide el código, sigue con la verificación en dos pasos', () => {
      component.chooseOrganization('o1');
      http.expectOne((r) => r.url.endsWith('/auth/login')).flush({ twoFactorRequired: true, challenge: 'reto-2' });
      fixture.detectChanges();
      expect(el().textContent).toContain('Verificación en dos pasos');
      expect(el().textContent).not.toContain('¿En qué organización entras?');
    });

    it('«Volver» regresa a la contraseña', () => {
      component.backToPassword();
      fixture.detectChanges();
      expect(el().querySelector('#auth-email')).not.toBeNull();
    });
  });
});
