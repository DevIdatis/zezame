import { testProviders } from '../../../testing/test-providers';
import { ComponentFixture, TestBed } from '@angular/core/testing';

import { NEVER } from 'rxjs';
import { AuthService } from 'services/auth.service';
import { LoginRegister } from './login-register';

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
});
