import { TestBed, fakeAsync, tick } from '@angular/core/testing';
import { HttpTestingController } from '@angular/common/http/testing';
import { testProviders } from '../../../../../../testing/test-providers';
import { TeamNow } from './team-now';
import { SignalRService } from '../../../../../core/services/signalR.service';
import { TeamStatus } from '../../../../../core/models';

describe('Ahora mismo — estado del equipo (BL-29)', () => {
  let notify: () => void;
  let http: HttpTestingController;

  const iso = (minutesAgo: number) => new Date(Date.now() - minutesAgo * 60_000).toISOString();
  const person = (over: Partial<TeamStatus>): TeamStatus => ({
    userId: 'u',
    fullName: 'Persona',
    role: 'Employee',
    state: 'idle',
    since: null,
    projectName: null,
    activityName: null,
    description: null,
    lastActivityAt: null,
    ...over,
  });
  const team: TeamStatus[] = [
    person({ userId: '1', fullName: 'Lucía Peñalver', state: 'working', since: iso(80), projectName: 'Campaña Ñandú', activityName: 'Diseño' }),
    person({ userId: '2', fullName: 'Íñigo Ramírez', state: 'paused', since: iso(5) }),
    person({ userId: '3', fullName: 'José Núñez', state: 'idle', lastActivityAt: iso(30) }),
  ];

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [
        ...testProviders,
        {
          provide: SignalRService,
          useValue: {
            onTeamStatusChanged: (fn: () => void) => {
              notify = fn;
              return { unsubscribe: () => undefined };
            },
          },
        },
      ],
    });
    http = TestBed.inject(HttpTestingController);
  });

  function render() {
    const fixture = TestBed.createComponent(TeamNow);
    fixture.detectChanges();
    http.expectOne((r) => r.url.endsWith('/team/status')).flush(team);
    fixture.detectChanges();
    return fixture;
  }

  it('muestra quién trabaja (en qué y desde cuándo), quién está en pausa y quién sin actividad', () => {
    const fixture = render();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('1 trabajando · 1 en pausa · 1 sin actividad');
    // Cada fila: nombre | estado | detalle.
    const rows = Array.from(el.querySelectorAll('li')).map((li) =>
      Array.from(li.querySelectorAll('p')).map((p) => p.textContent!.trim()),
    );
    expect(rows[0][0]).toBe('Lucía Peñalver');
    expect(rows[0][1]).toMatch(/^Trabajando desde \d\d:\d\d \(1 h 20 min\)$/);
    expect(rows[0][2]).toBe('Campaña Ñandú · Diseño');
    expect(rows[1]).toEqual(['Íñigo Ramírez', jasmine.stringMatching(/^En pausa desde \d\d:\d\d \(5 min\)$/)]);
    expect(rows[2][1]).toBe('Sin actividad');
    expect(rows[2][2]).toMatch(/^Último registro: \d\d:\d\d$/);
    fixture.destroy();
  });

  it('vuelve a pedir el estado al llegar el aviso de SignalR (agrupando avisos seguidos)', fakeAsync(() => {
    const fixture = render();
    notify();
    notify();
    notify();
    tick(300);
    const again = http.expectOne((r) => r.url.endsWith('/team/status'));
    again.flush([{ ...team[0], state: 'idle', since: null, lastActivityAt: iso(0) }]);
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('0 trabajando · 0 en pausa · 1 sin actividad');
    fixture.destroy();
  }));

  it('avisa si no se puede cargar', () => {
    const fixture = TestBed.createComponent(TeamNow);
    fixture.detectChanges();
    http.expectOne((r) => r.url.endsWith('/team/status')).flush('x', { status: 500, statusText: 'Error' });
    fixture.detectChanges();
    expect(fixture.nativeElement.textContent).toContain('No se pudo cargar el estado del equipo.');
    fixture.destroy();
  });
});
