import { DebugElement, Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { testProviders } from '../testing/test-providers';
import { Timer } from './dashboard/pages/timer/timer';
import { Calendar } from './dashboard/pages/calendar/calendar';
import { Projects } from './dashboard/pages/projects/projects';
import { Reports } from './dashboard/pages/reports/reports';
import { Team } from './dashboard/pages/team/team';
import { Settings } from './dashboard/pages/settings/settings';
import { Dashboard } from './dashboard/dashboard';
import { Navbar } from './shared/navbar/navbar';
import { AuthorizationService } from './core/services/authorization.service';

/**
 * BL-24: ningún botón visible puede estar «muerto». Un botón habilitado debe tener un manejador
 * de click en la plantilla, enviar un formulario o navegar (routerLink). Lo que aún no funciona
 * no se muestra.
 */
function deadButtons(fixture: ComponentFixture<unknown>): string[] {
  return fixture.debugElement
    .queryAll(By.css('button, a'))
    .filter((de: DebugElement) => {
      const el = de.nativeElement as HTMLButtonElement | HTMLAnchorElement;
      if (el instanceof HTMLButtonElement && el.disabled) return false;
      if (el instanceof HTMLAnchorElement && (el.getAttribute('href') ?? '') !== '' && el.getAttribute('href') !== '#') return false;
      if (el.hasAttribute('routerLink') || el.hasAttribute('ng-reflect-router-link')) return false;
      if (el instanceof HTMLButtonElement && el.type === 'submit' && el.form) return false;
      return !de.listeners.some((l) => l.name === 'click');
    })
    .map((de) => (de.nativeElement as HTMLElement).outerHTML.replace(/\s+/g, ' ').slice(0, 140));
}

async function render<T>(component: Type<T>): Promise<ComponentFixture<T>> {
  const fixture = TestBed.createComponent(component);
  fixture.detectChanges();
  return fixture;
}

describe('Controles sin función (BL-24)', () => {
  beforeEach(() => {
    // Propietario: ve todos los controles de administración.
    TestBed.configureTestingModule({ providers: [...testProviders] });
    const authz = TestBed.inject(AuthorizationService);
    spyOn(authz, 'isOwner').and.returnValue(true);
    spyOn(authz, 'isAdmin').and.returnValue(true);
  });

  const screens: [string, Type<unknown>][] = [
    ['Temporizador', Timer],
    ['Calendario', Calendar],
    ['Proyectos', Projects],
    ['Reportes', Reports],
    ['Equipo', Team],
    ['Panel (menú lateral)', Dashboard],
    ['Barra de la web pública', Navbar],
  ];
  for (const [name, component] of screens) {
    it(`${name}: todos los botones hacen algo`, async () => {
      const fixture = await render(component);
      expect(deadButtons(fixture)).withContext('botones sin acción').toEqual([]);
    });
  }

  it('Ajustes: todos los botones de todas las pestañas hacen algo', async () => {
    const fixture = await render(Settings);
    for (const tab of fixture.componentInstance.tabs) {
      fixture.componentInstance.setTab(tab.id);
      fixture.detectChanges();
      expect(deadButtons(fixture)).withContext(`pestaña ${tab.label}`).toEqual([]);
    }
  });

  // Las notificaciones volvieron con BL-35, ya guardadas en la cuenta (ver notification-settings.spec).
  it('Ajustes: no se ofrecen preferencias que no tienen efecto (acento, idioma, push)', async () => {
    const fixture = await render(Settings);
    const s = fixture.componentInstance;
    for (const tab of s.tabs) {
      s.setTab(tab.id);
      fixture.detectChanges();
      const text = (fixture.nativeElement as HTMLElement).textContent ?? '';
      expect(text).not.toContain('Color de acento');
      expect(text).not.toContain('Idioma');
      expect(text).not.toContain('Notificaciones push');
    }
  });

  it('Reportes: no hay botón «Filtrar» sin función', async () => {
    const fixture = await render(Reports);
    const labels = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('button')).map((b) => b.textContent?.trim());
    expect(labels).not.toContain('Filtrar');
  });
});
