import { testProviders } from '../../../../testing/test-providers';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { of } from 'rxjs';

import { Timer } from './timer';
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
});
