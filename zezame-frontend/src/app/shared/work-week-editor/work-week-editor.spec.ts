import { TestBed } from '@angular/core/testing';
import { WorkWeekEditor, minutesLabel } from './work-week-editor';

describe('WorkWeekEditor', () => {
  it('convierte horas a minutos y muestra el total semanal', () => {
    const fixture = TestBed.createComponent(WorkWeekEditor);
    fixture.componentInstance.days.set([480, 480, 480, 480, 480, 0, 0]);
    fixture.detectChanges();
    const total = fixture.nativeElement.querySelector('[data-testid="weekly-total"]');
    expect(total.textContent).toContain('40:00');

    fixture.componentInstance.set(4, '4,5');
    fixture.componentInstance.set(5, '30'); // como mucho 24 h
    fixture.componentInstance.set(6, '-2'); // nunca negativo
    expect(fixture.componentInstance.days()).toEqual([480, 480, 480, 480, 270, 1440, 0]);
  });

  it('formatea minutos como H:MM', () => {
    expect(minutesLabel(450)).toBe('7:30');
    expect(minutesLabel(2400)).toBe('40:00');
  });
});
