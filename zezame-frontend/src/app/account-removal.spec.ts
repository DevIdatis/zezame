import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { testProviders } from '../testing/test-providers';
import { Settings } from './dashboard/pages/settings/settings';
import { Team } from './dashboard/pages/team/team';
import { AuthorizationService } from './core/services/authorization.service';
import { AuthService } from './core/services/auth.service';
import { ErrorModalService } from './core/services/error-modal.service';
import { ErrorModal } from './shared/error-modal/error-modal';
import { Member } from './core/models';

/** BL-23: baja de miembros (Equipo) y de la propia cuenta, y descarga de datos (Ajustes). */
describe('Baja y datos personales (BL-23)', () => {
  let http: HttpTestingController;

  function setup(owner: boolean) {
    TestBed.configureTestingModule({ providers: [...testProviders] });
    spyOn(TestBed.inject(AuthorizationService), 'isOwner').and.returnValue(owner);
    http = TestBed.inject(HttpTestingController);
  }

  function openSecurity(): HTMLElement {
    const fixture = TestBed.createComponent(Settings);
    fixture.componentInstance.activeTab.set('security');
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  const buttonWith = (root: HTMLElement, text: string) =>
    Array.from(root.querySelectorAll('button')).find((b) => b.textContent?.trim() === text);

  it('Ajustes: un miembro se da de baja confirmando su contraseña y se cierra su sesión', () => {
    setup(false);
    const forceLogout = spyOn(TestBed.inject(AuthService), 'forceLogout');
    const fixture = TestBed.createComponent(Settings);
    fixture.componentInstance.activeTab.set('security');
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;

    buttonWith(root, 'Darme de baja')!.click();
    fixture.detectChanges();
    const input = root.querySelector<HTMLInputElement>('#leave-password')!;
    expect(input.labels?.length).toBe(1);
    input.value = 'mi-clave';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    input.form!.dispatchEvent(new Event('submit'));

    const req = http.expectOne((r) => r.method === 'DELETE' && r.url.endsWith('/users/me'));
    expect(req.request.body).toEqual({ password: 'mi-clave' });
    expect(req.request.withCredentials).toBeTrue();
    req.flush({ anonymized: false, retainUntil: '2030-12-10T00:00:00Z' });
    expect(forceLogout).toHaveBeenCalled();

    // El aviso final es de éxito (check verde), no de error.
    const modal = TestBed.createComponent(ErrorModal);
    modal.detectChanges();
    const html = (modal.nativeElement as HTMLElement).innerHTML;
    expect(html).toContain('Te has dado de baja');
    expect(html).toContain('text-green-500');
    TestBed.inject(ErrorModalService).close();
  });

  it('Ajustes: con contraseña incorrecta muestra el error y no cierra la sesión', () => {
    setup(false);
    const forceLogout = spyOn(TestBed.inject(AuthService), 'forceLogout');
    const fixture = TestBed.createComponent(Settings);
    const c = fixture.componentInstance;
    c.leavePassword.set('mala');
    c.leaveAccount();
    http.expectOne((r) => r.method === 'DELETE' && r.url.endsWith('/users/me'))
      .flush({ message: 'La contraseña no es correcta.' }, { status: 400, statusText: 'Bad Request' });
    expect(c.leaveError()).toBe('La contraseña no es correcta.');
    expect(forceLogout).not.toHaveBeenCalled();
  });

  it('Ajustes: el propietario no puede darse de baja; se le indica que ceda la propiedad', () => {
    setup(true);
    const root = openSecurity();
    expect(buttonWith(root, 'Darme de baja')).toBeUndefined();
    expect(root.textContent).toContain('transfiere la propiedad');
  });

  it('Ajustes: «Descargar» pide mis datos en JSON', () => {
    setup(false);
    const root = openSecurity();
    buttonWith(root, 'Descargar')!.click();
    const req = http.expectOne((r) => r.url.endsWith('/users/me/export'));
    expect(req.request.responseType).toBe('blob');
  });

  it('Equipo: dar de baja envía anonymizeNow según la casilla', () => {
    setup(true);
    const fixture = TestBed.createComponent(Team);
    const team = fixture.componentInstance;
    const m = { id: 'u-1', fullName: 'Lucía Peñalver' } as Member;

    team.askRemove(m);
    fixture.detectChanges();
    const dialog = (fixture.nativeElement as HTMLElement).querySelector('[role=alertdialog]')!;
    expect(dialog.textContent).toContain('registro de jornada se conserva');
    const box = dialog.querySelector<HTMLInputElement>('input[type=checkbox]')!;
    box.click();
    fixture.detectChanges();
    team.confirmRemove();

    const req = http.expectOne((r) => r.method === 'DELETE' && r.url.endsWith('/members/u-1'));
    expect(req.request.params.get('anonymizeNow')).toBe('true');
    req.flush({ anonymized: true, retainUntil: null });
    expect(team.removeTarget()).toBeNull();
  });
});
