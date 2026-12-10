import { testProviders } from '../../../../testing/test-providers';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';

import { Timer, forgottenElapsed } from './timer';
import { TimeService } from 'services/time.service';
import { RecentItem } from './panel-data';

describe('Timer', () => {
  let component: Timer;
  let fixture: ComponentFixture<Timer>;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [Timer],
      providers: [...testProviders],
    }).compileComponents();

    fixture = TestBed.createComponent(Timer);
    component = fixture.componentInstance;
    fixture.detectChanges();
  });

  it('should create', () => {
    expect(component).toBeTruthy();
  });

  describe('«Continuar» en la actividad reciente (BL-28)', () => {
    const item: RecentItem = {
      id: 'e1',
      projectId: 'p1',
      projectName: 'Campaña Ñandú',
      activityId: 'a1',
      task: 'Diseño',
      startDescription: 'Diseño',
      minutes: 45,
      when: 'Hoy, 09:30',
    };

    beforeEach(() => {
      component.recentActivity.set([item]);
      fixture.detectChanges();
    });

    const button = () =>
      fixture.nativeElement.querySelector('[aria-label="Continuar: Diseño (Campaña Ñandú)"]') as HTMLButtonElement;

    it('arranca el temporizador con el mismo proyecto y la misma tarea', () => {
      const start = spyOn(TestBed.inject(TimeService), 'start').and.returnValue(of(void 0));
      button().click();
      expect(start).toHaveBeenCalledWith('Diseño', 'p1', 'a1');
      expect(component.currentTask()).toBe('Diseño');
    });

    it('no se puede mientras el temporizador está en marcha', () => {
      const start = spyOn(TestBed.inject(TimeService), 'start').and.returnValue(of(void 0));
      component.status.set('working');
      fixture.detectChanges();
      expect(button().disabled).toBeTrue();
      component.continueActivity(item);
      expect(start).not.toHaveBeenCalled();
    });
  });

  describe('Temporizador olvidado (BL-31)', () => {
    const banner = () => fixture.nativeElement.querySelector('[role="alert"]') as HTMLElement | null;
    const open = (status: 'working' | 'paused', seconds: number) => {
      (component as unknown as { openSince: { set(v: string): void } }).openSince.set('2026-12-10T07:00:00Z');
      component.status.set(status);
      component.elapsed.set(seconds);
      fixture.detectChanges();
    };

    it('no avisa antes de las 10 h', () => {
      open('working', 9 * 3600 + 59 * 60);
      expect(banner()).toBeNull();
    });

    it('avisa a partir de las 10 h y permite detenerlo', () => {
      open('working', 10 * 3600 + 5 * 60);
      expect(banner()!.textContent).toContain('Llevas 10 h 05 min con el temporizador en marcha');
      const stop = spyOn(component, 'stop');
      Array.from(banner()!.querySelectorAll('button')).find((b) => b.textContent!.includes('Detener ahora'))!.click();
      expect(stop).toHaveBeenCalled();
    });

    it('avisa también de una pausa olvidada y respeta «Sigo trabajando» para ese registro', () => {
      open('paused', 12 * 3600);
      expect(banner()!.textContent).toContain('en pausa');
      Array.from(banner()!.querySelectorAll('button')).find((b) => b.textContent!.includes('Sigo trabajando'))!.click();
      fixture.detectChanges();
      expect(banner()).toBeNull();
    });

    it('usa el umbral que indica la API', () => {
      component.forgottenHours.set(6);
      open('working', 6 * 3600);
      expect(banner()).not.toBeNull();
    });

    it('formatea la duración como en el email', () => {
      expect(forgottenElapsed(605 * 60)).toBe('10 h 05 min');
      expect(forgottenElapsed((3 * 24 * 60 + 125) * 60)).toBe('3 días y 2 h');
    });
  });
});
