import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { testProviders } from '../testing/test-providers';
import { Timer } from './dashboard/pages/timer/timer';
import { Calendar } from './dashboard/pages/calendar/calendar';
import { Projects } from './dashboard/pages/projects/projects';
import { Settings } from './dashboard/pages/settings/settings';
import { Dashboard } from './dashboard/dashboard';
import { Navbar } from './shared/navbar/navbar';

/** Botones y enlaces sin nombre accesible (ni texto, ni aria-label, ni title). */
function unnamed(root: HTMLElement): string[] {
  return Array.from(root.querySelectorAll<HTMLElement>('button, a[href]'))
    .filter((el) => {
      const text = (el.textContent ?? '').trim();
      const label = el.getAttribute('aria-label') || el.getAttribute('title') || el.getAttribute('aria-labelledby');
      return !text && !label;
    })
    .map((el) => el.outerHTML.slice(0, 120));
}

/** Campos sin etiqueta: ni <label> asociado ni aria-label. */
function unlabeled(root: HTMLElement): string[] {
  return Array.from(root.querySelectorAll<HTMLInputElement>('input:not([type=hidden]), select, textarea'))
    .filter((el) => !(el.labels && el.labels.length) && !el.getAttribute('aria-label') && !el.getAttribute('aria-labelledby'))
    .map((el) => el.outerHTML.slice(0, 120));
}

describe('Accesibilidad: nombres de controles (BL-21)', () => {
  const screens: [string, Type<unknown>][] = [
    ['Temporizador', Timer],
    ['Calendario', Calendar],
    ['Proyectos', Projects],
    ['Ajustes', Settings],
    ['Panel (menú lateral)', Dashboard],
    ['Barra de la web pública', Navbar],
  ];

  for (const [name, component] of screens) {
    it(`${name}: todos los botones y campos tienen nombre`, async () => {
      await TestBed.configureTestingModule({ imports: [component], providers: [...testProviders] }).compileComponents();
      const fixture = TestBed.createComponent(component);
      fixture.detectChanges();

      fixture.detectChanges();
      const root = fixture.nativeElement as HTMLElement;
      expect(unnamed(root)).withContext('botones sin nombre').toEqual([]);
      expect(unlabeled(root)).withContext('campos sin etiqueta').toEqual([]);
    });
  }
});
