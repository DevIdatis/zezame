import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { SelectField, SelectOption } from './select';
import { DatePicker } from './date-picker';
import { TimeInput } from './time-input';
import { addMonths, parseDate, parseTime, weekdayMon0 } from './date-utils';

function key(el: Element, k: string, init: KeyboardEventInit = {}) {
  const e = new KeyboardEvent('keydown', { key: k, bubbles: true, cancelable: true, ...init });
  el.dispatchEvent(e);
  return e;
}

describe('Utilidades de fecha y hora (BL-27)', () => {
  it('lee fechas en formato español y rechaza las imposibles', () => {
    expect(parseDate('5/11/2026')).toBe('2026-11-05');
    expect(parseDate('05-11-26')).toBe('2026-11-05');
    expect(parseDate('2026-11-05')).toBe('2026-11-05');
    expect(parseDate('29/02/2028')).toBe('2028-02-29');
    expect(parseDate('29/02/2026')).toBeNull();
    expect(parseDate('31/04/2026')).toBeNull();
    expect(parseDate('mañana')).toBeNull();
  });

  it('suma meses sin saltarse febrero y empieza la semana en lunes', () => {
    expect(addMonths('2026-01-31', 1)).toBe('2026-02-28');
    expect(addMonths('2026-12-15', 1)).toBe('2027-01-15');
    expect(weekdayMon0('2026-12-07')).toBe(0); // lunes
    expect(weekdayMon0('2026-12-13')).toBe(6); // domingo
  });

  it('lee horas en 24 h', () => {
    expect(parseTime('9')).toBe('09:00');
    expect(parseTime('930')).toBe('09:30');
    expect(parseTime('09.30')).toBe('09:30');
    expect(parseTime('23:59')).toBe('23:59');
    expect(parseTime('24:00')).toBeNull();
    expect(parseTime('9:5')).toBeNull();
  });
});

@Component({
  imports: [SelectField],
  template: `
    <label for="fruta">Fruta</label>
    <app-select inputId="fruta" [options]="options" [(value)]="value" />
  `,
})
class SelectHost {
  options: SelectOption[] = [
    { value: 'a', label: 'Albaricoque' },
    { value: 'b', label: 'Banana' },
    { value: 'c', label: 'Cereza', disabled: true },
    { value: 'd', label: 'Dátil' },
    { value: 'e', label: 'Ñora' },
  ];
  value = signal('b');
}

describe('app-select (BL-27)', () => {
  let fixture: ComponentFixture<SelectHost>;
  let trigger: HTMLButtonElement;
  const list = () => fixture.nativeElement.querySelector('[role=listbox]') as HTMLElement | null;
  const activeLabel = () =>
    document.getElementById(trigger.getAttribute('aria-activedescendant') ?? '')?.textContent?.trim();

  beforeEach(() => {
    fixture = TestBed.createComponent(SelectHost);
    fixture.detectChanges();
    trigger = fixture.nativeElement.querySelector('[role=combobox]');
  });

  it('es un combobox accesible asociado a su etiqueta y muestra el valor', () => {
    expect(trigger.id).toBe('fruta');
    expect(trigger.getAttribute('aria-haspopup')).toBe('listbox');
    expect(trigger.getAttribute('aria-expanded')).toBe('false');
    expect(trigger.textContent).toContain('Banana');
    (fixture.nativeElement.querySelector('label') as HTMLLabelElement).click();
    fixture.detectChanges();
    expect(list()).not.toBeNull();
  });

  it('se maneja con el teclado y salta las opciones desactivadas', () => {
    trigger.focus();
    key(trigger, 'ArrowDown');
    fixture.detectChanges();
    expect(trigger.getAttribute('aria-expanded')).toBe('true');
    expect(list()!.getAttribute('aria-labelledby')).toBe('fruta');
    expect(activeLabel()).toBe('Banana');
    key(trigger, 'ArrowDown');
    fixture.detectChanges();
    expect(activeLabel()).toBe('Dátil'); // Cereza está desactivada
    key(trigger, 'End');
    fixture.detectChanges();
    expect(activeLabel()).toBe('Ñora');
    key(trigger, 'Home');
    fixture.detectChanges();
    expect(activeLabel()).toBe('Albaricoque');
    key(trigger, 'Enter');
    fixture.detectChanges();
    expect(fixture.componentInstance.value()).toBe('a');
    expect(list()).toBeNull();
    expect(document.activeElement).toBe(trigger);
  });

  it('escribir una letra salta a la opción (sin tildes) y Escape cierra sin cambiar ni cerrar el diálogo', () => {
    const outer = jasmine.createSpy('escape del diálogo');
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && outer();
    document.addEventListener('keydown', onKey);
    try {
      key(trigger, 'ArrowDown');
      fixture.detectChanges();
      key(trigger, 'n');
      fixture.detectChanges();
      expect(activeLabel()).toBe('Ñora');
      key(trigger, 'Escape');
      fixture.detectChanges();
      expect(list()).toBeNull();
      expect(fixture.componentInstance.value()).toBe('b');
      expect(outer).not.toHaveBeenCalled();
    } finally {
      document.removeEventListener('keydown', onKey);
    }
  });

  it('marca la opción elegida y se elige con el ratón', () => {
    trigger.click();
    fixture.detectChanges();
    const options = Array.from(list()!.querySelectorAll('[role=option]'));
    expect(options.map((o) => o.getAttribute('aria-selected'))).toEqual(['false', 'true', 'false', 'false', 'false']);
    expect(options[2].getAttribute('aria-disabled')).toBe('true');
    (options[2] as HTMLElement).click();
    fixture.detectChanges();
    expect(fixture.componentInstance.value()).toBe('b'); // desactivada: no cambia
    (options[3] as HTMLElement).click();
    fixture.detectChanges();
    expect(fixture.componentInstance.value()).toBe('d');
  });

  it('se cierra al pulsar fuera', () => {
    trigger.click();
    fixture.detectChanges();
    document.body.dispatchEvent(new Event('pointerdown', { bubbles: true }));
    fixture.detectChanges();
    expect(list()).toBeNull();
  });
});

@Component({
  imports: [DatePicker],
  template: `
    <label for="dia">Día</label>
    <app-date-picker inputId="dia" [min]="min" [max]="max" [clearable]="true" [(value)]="value" />
  `,
})
class DateHost {
  min = '2026-11-03';
  max = '2026-12-20';
  value = signal('2026-11-30');
}

describe('app-date-picker (BL-27)', () => {
  let fixture: ComponentFixture<DateHost>;
  let field: HTMLInputElement;
  const toggle = () => fixture.nativeElement.querySelector('button[aria-haspopup=dialog]') as HTMLButtonElement;
  const dialog = () => fixture.nativeElement.querySelector('[role=dialog]') as HTMLElement | null;
  const type = (text: string) => {
    field.value = text;
    field.dispatchEvent(new Event('input'));
    key(field, 'Enter');
    fixture.detectChanges();
  };

  beforeEach(() => {
    fixture = TestBed.createComponent(DateHost);
    fixture.detectChanges();
    field = fixture.nativeElement.querySelector('#dia');
  });

  it('muestra la fecha en dd/mm/aaaa y acepta lo que se escribe', () => {
    expect(field.value).toBe('30/11/2026');
    type('5/12/2026');
    expect(fixture.componentInstance.value()).toBe('2026-12-05');
    expect(field.value).toBe('05/12/2026');
  });

  it('avisa si la fecha no existe o se sale del rango y no cambia el valor', () => {
    type('31/11/2026');
    expect(field.getAttribute('aria-invalid')).toBe('true');
    expect(fixture.nativeElement.textContent).toContain('entre el 03/11/2026 y el 20/12/2026');
    expect(fixture.componentInstance.value()).toBe('2026-11-30');
    type('01/11/2026');
    expect(fixture.componentInstance.value()).toBe('2026-11-30');
    type('');
    expect(fixture.componentInstance.value()).toBe(''); // se puede borrar
  });

  it('el calendario se maneja con el teclado (patrón date picker dialog)', () => {
    toggle().click();
    fixture.detectChanges();
    expect(toggle().getAttribute('aria-expanded')).toBe('true');
    expect(dialog()!.textContent).toContain('noviembre de 2026');
    let focused = document.activeElement as HTMLElement;
    expect(focused.getAttribute('data-iso')).toBe('2026-11-30');
    expect(focused.getAttribute('aria-selected')).toBe('true');
    expect(focused.getAttribute('aria-label')).toBe('lunes, 30 de noviembre de 2026');

    key(focused, 'ArrowRight');
    fixture.detectChanges();
    focused = document.activeElement as HTMLElement;
    expect(focused.getAttribute('data-iso')).toBe('2026-12-01');
    expect(dialog()!.textContent).toContain('diciembre de 2026');

    key(focused, 'PageDown'); // enero queda fuera del máximo: se queda en el máximo
    fixture.detectChanges();
    focused = document.activeElement as HTMLElement;
    expect(focused.getAttribute('data-iso')).toBe('2026-12-20');

    key(focused, 'Home');
    fixture.detectChanges();
    focused = document.activeElement as HTMLElement;
    expect(focused.getAttribute('data-iso')).toBe('2026-12-14'); // lunes

    key(focused, 'Enter');
    fixture.detectChanges();
    expect(fixture.componentInstance.value()).toBe('2026-12-14');
    expect(dialog()).toBeNull();
    expect(document.activeElement).toBe(toggle());
  });

  it('los días fuera de rango están desactivados y Escape cierra sin elegir', () => {
    toggle().click();
    fixture.detectChanges();
    const day2 = dialog()!.querySelector('[data-iso="2026-11-02"]') as HTMLButtonElement;
    expect(day2.disabled).toBeTrue();
    const outer = jasmine.createSpy('escape del diálogo');
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && outer();
    document.addEventListener('keydown', onKey);
    try {
      key(document.activeElement!, 'Escape');
      fixture.detectChanges();
    } finally {
      document.removeEventListener('keydown', onKey);
    }
    expect(dialog()).toBeNull();
    expect(outer).not.toHaveBeenCalled();
    expect(fixture.componentInstance.value()).toBe('2026-11-30');
  });
});

@Component({
  imports: [TimeInput],
  template: `<label for="hora">Hora</label><app-time-input inputId="hora" [(value)]="value" />`,
})
class TimeHost {
  value = signal('09:00');
}

describe('app-time-input (BL-27)', () => {
  let fixture: ComponentFixture<TimeHost>;
  let field: HTMLInputElement;
  const write = (text: string) => {
    field.value = text;
    field.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  };

  beforeEach(() => {
    fixture = TestBed.createComponent(TimeHost);
    fixture.detectChanges();
    field = fixture.nativeElement.querySelector('#hora');
  });

  it('avisa en cuanto lo escrito es una hora completa y completa lo abreviado al salir', () => {
    write('1');
    expect(fixture.componentInstance.value()).toBe('09:00');
    expect(field.value).toBe('1'); // no pisa lo que se escribe
    write('1745');
    expect(fixture.componentInstance.value()).toBe('17:45');
    write('8');
    field.dispatchEvent(new Event('blur'));
    fixture.detectChanges();
    expect(fixture.componentInstance.value()).toBe('08:00');
    expect(field.value).toBe('08:00');
  });

  it('rechaza horas imposibles', () => {
    write('25:00');
    field.dispatchEvent(new Event('blur'));
    fixture.detectChanges();
    expect(field.getAttribute('aria-invalid')).toBe('true');
    expect(fixture.componentInstance.value()).toBe('09:00');
  });

  it('flecha abajo abre la lista de horas en la actual y Intro elige', () => {
    field.focus();
    key(field, 'ArrowDown');
    fixture.detectChanges();
    expect(field.getAttribute('aria-expanded')).toBe('true');
    const active = () => document.getElementById(field.getAttribute('aria-activedescendant')!)!.textContent!.trim();
    expect(active()).toBe('09:00');
    key(field, 'ArrowDown');
    fixture.detectChanges();
    expect(active()).toBe('09:15');
    key(field, 'Enter');
    fixture.detectChanges();
    expect(fixture.componentInstance.value()).toBe('09:15');
    expect(field.getAttribute('aria-expanded')).toBe('false');
  });
});
