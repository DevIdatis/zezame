import { TestBed } from '@angular/core/testing';
import { FormControl, FormGroup } from '@angular/forms';
import { PASSWORD_RULES, PasswordInput, PasswordMatch, passwordsMatch, strongPassword } from './password-input';

describe('password-input', () => {
  it('aplica la misma política que la API', () => {
    expect(strongPassword(new FormControl('corta1A'))).toEqual({ weakPassword: true });
    expect(strongPassword(new FormControl('sinmayuscula1'))).toEqual({ weakPassword: true });
    expect(strongPassword(new FormControl('SINMINUSCULA1'))).toEqual({ weakPassword: true });
    expect(strongPassword(new FormControl('SinNumeroAqui'))).toEqual({ weakPassword: true });
    expect(strongPassword(new FormControl('Valida123'))).toBeNull();
    expect(PASSWORD_RULES.length).toBe(4);
  });

  it('exige que la confirmación coincida', () => {
    const group = new FormGroup(
      { password: new FormControl('Valida123'), confirm: new FormControl('Valida12') },
      { validators: passwordsMatch('password', 'confirm') },
    );
    expect(group.errors).toEqual({ passwordMismatch: true });
    group.controls.confirm.setValue('Valida123');
    expect(group.errors).toBeNull();
  });

  it('muestra los requisitos antes de escribir y el botón del ojo con nombre accesible', () => {
    const fixture = TestBed.createComponent(PasswordInput);
    fixture.detectChanges();
    const el: HTMLElement = fixture.nativeElement;
    expect(el.querySelectorAll('li').length).toBe(4);
    const eye = el.querySelector('button')!;
    expect(eye.getAttribute('aria-label')).toBe('Mostrar contraseña');
    eye.click();
    fixture.detectChanges();
    expect(el.querySelector('input')!.type).toBe('text');
    expect(eye.getAttribute('aria-label')).toBe('Ocultar contraseña');
  });

  it('avisa en vivo si la confirmación coincide', () => {
    const fixture = TestBed.createComponent(PasswordMatch);
    const text = () => (fixture.nativeElement as HTMLElement).textContent?.trim();
    fixture.componentRef.setInput('password', 'Valida123');
    fixture.componentRef.setInput('confirm', '');
    fixture.detectChanges();
    expect(text()).toBe('');
    fixture.componentRef.setInput('confirm', 'Valida1');
    fixture.detectChanges();
    expect(text()).toBe('Las contraseñas no coinciden');
    fixture.componentRef.setInput('confirm', 'Valida123');
    fixture.detectChanges();
    expect(text()).toBe('Las contraseñas coinciden');
  });
});
