import { TestBed } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { testProviders } from '../../../../../../testing/test-providers';
import { NotificationSettings } from './notification-settings';

describe('Notificaciones por email en Ajustes (BL-35)', () => {
  let http: HttpTestingController;
  const url = (r: { url: string }) => r.url.endsWith('/users/me/notification-preferences');

  function render() {
    TestBed.configureTestingModule({ providers: [...testProviders] });
    http = TestBed.inject(HttpTestingController);
    const fixture = TestBed.createComponent(NotificationSettings);
    fixture.detectChanges();
    http.expectOne(url).flush({ timer: true, corrections: true, tasks: false, team: false });
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const sw = (key: string) => el.querySelector<HTMLInputElement>(`#notif-${key}`)!;
    return { fixture, el, sw };
  }

  afterEach(() => http.verify());

  it('muestra cada categoría como interruptor con su estado y Seguridad como fija', () => {
    const { el, sw } = render();
    expect(sw('timer').getAttribute('role')).toBe('switch');
    expect(sw('timer').checked).toBeTrue();
    expect(sw('tasks').checked).toBeFalse();
    // El interruptor se anuncia con su nombre y su explicación.
    expect(el.querySelector('label[for="notif-tasks"]')!.textContent).toContain('Tareas y proyectos');
    expect(sw('tasks').getAttribute('aria-describedby')).toBe('notif-tasks-hint');
    expect(el.querySelector('[data-testid="notif-security"]')!.textContent).toContain('Siempre');
    expect(el.querySelector('#notif-security')).toBeNull();
  });

  it('guarda al cambiar y confirma', () => {
    const { fixture, el, sw } = render();
    sw('tasks').click();
    const req = http.expectOne((r) => url(r) && r.method === 'PUT');
    expect(req.request.body).toEqual({ timer: true, corrections: true, tasks: true, team: false });
    expect(sw('tasks').disabled).toBeFalse(); // aún sin detectChanges
    req.flush({ timer: true, corrections: true, tasks: true, team: false });
    fixture.detectChanges();
    expect(sw('tasks').checked).toBeTrue();
    expect(el.textContent).toContain('Tareas y proyectos: te lo enviaremos por email');
  });

  it('si no se puede guardar, vuelve al estado anterior y lo dice', () => {
    const { fixture, el, sw } = render();
    sw('timer').click();
    http.expectOne((r) => url(r) && r.method === 'PUT').flush(null, { status: 500, statusText: 'Error' });
    fixture.detectChanges();
    expect(sw('timer').checked).toBeTrue();
    expect(el.querySelector('[role="alert"]')!.textContent).toContain('No se ha podido guardar');
  });
});
