import { Type } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { testProviders } from '../testing/test-providers';
import { Main } from './main/main';
import { LoginRegister } from './auth/login-register/login-register';
import { Dashboard } from './dashboard/dashboard';
import { Timer } from './dashboard/pages/timer/timer';
import { Calendar } from './dashboard/pages/calendar/calendar';
import { Projects } from './dashboard/pages/projects/projects';
import { Reports } from './dashboard/pages/reports/reports';
import { TimeReport } from './dashboard/pages/time-report/time-report';
import { Team } from './dashboard/pages/team/team';
import { Billing } from './dashboard/pages/billing/billing';
import { Settings } from './dashboard/pages/settings/settings';
import { ROLE_INFO } from './dashboard/pages/team/team-labels';
import { AuthorizationService } from './core/services/authorization.service';

/**
 * BL-26 (FB-04, INC-23): la interfaz está en español. Falla si un texto visible, un aria-label,
 * un title o un placeholder contiene palabras de interfaz en inglés («Timer», «focus», «Loading»…).
 * Los nombres propios (Zezame, Stripe, Excel, PDF, CSV) y los nombres de plan no cuentan.
 */
const ENGLISH = new RegExp(
  '\\b(' +
    [
      'timer', 'focus', 'dashboard', 'settings', 'reports?', 'projects?', 'calendar', 'team', 'billing',
      'loading', 'save', 'cancel', 'delete', 'edit', 'search', 'filter', 'export', 'today', 'week', 'month',
      'hours', 'minutes', 'tasks?', 'members?', 'invite', 'owner', 'admin', 'manager', 'employee',
      'active', 'paused', 'pending', 'done', 'welcome', 'hello', 'sign (in|up|out)', 'log ?(in|out)',
      'start', 'stop', 'pause', 'resume', 'break', 'level', 'streak', 'productivity', 'overview',
      'profile', 'password', 'submit', 'next', 'previous', 'close', 'open', 'more', 'view all', 'see all',
      'untitled', 'unknown', 'others?', 'no data', 'coming soon', 'success',
    ].join('|') +
    ')\\b',
  'i',
);

function englishTexts(root: HTMLElement): string[] {
  const found: string[] = [];
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  for (let n = walker.nextNode(); n; n = walker.nextNode()) {
    const text = (n.textContent ?? '').trim();
    if (text && ENGLISH.test(text)) found.push(text.slice(0, 80));
  }
  for (const el of Array.from(root.querySelectorAll<HTMLElement>('[aria-label], [title], [placeholder]'))) {
    for (const attr of ['aria-label', 'title', 'placeholder']) {
      const value = el.getAttribute(attr);
      if (value && ENGLISH.test(value)) found.push(`@${attr}="${value.slice(0, 80)}"`);
    }
  }
  return found;
}

function render<T>(component: Type<T>): ComponentFixture<T> {
  const fixture = TestBed.createComponent(component);
  fixture.detectChanges();
  return fixture;
}

describe('Textos en español (BL-26)', () => {
  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [...testProviders] });
    // Propietario: ve todas las secciones y controles.
    const authz = TestBed.inject(AuthorizationService);
    spyOn(authz, 'isOwner').and.returnValue(true);
    spyOn(authz, 'isAdmin').and.returnValue(true);
  });

  const screens: [string, Type<unknown>][] = [
    ['Página pública', Main],
    ['Acceso y registro', LoginRegister],
    ['Menú lateral', Dashboard],
    ['Temporizador', Timer],
    ['Calendario', Calendar],
    ['Proyectos', Projects],
    ['Reportes', Reports],
    ['Informe por persona', TimeReport],
    ['Equipo', Team],
    ['Facturación', Billing],
  ];
  for (const [name, component] of screens) {
    it(`${name}: sin textos en inglés`, () => {
      expect(englishTexts(render(component).nativeElement)).withContext(name).toEqual([]);
    });
  }

  it('Ajustes: sin textos en inglés en ninguna pestaña', () => {
    const fixture = render(Settings);
    for (const tab of fixture.componentInstance.tabs) {
      fixture.componentInstance.setTab(tab.id);
      fixture.detectChanges();
      expect(englishTexts(fixture.nativeElement)).withContext(tab.label).toEqual([]);
    }
  });

  it('los roles se muestran en español', () => {
    expect(Object.values(ROLE_INFO).map((r) => r.label)).toEqual(
      jasmine.arrayWithExactContents(['Propietario', 'Administrador', 'Responsable', 'Empleado']),
    );
  });

  it('el detector encuentra textos en inglés (control del propio test)', () => {
    const div = document.createElement('div');
    div.innerHTML = '<span>Pro Timer</span><button aria-label="Tiempo focus"></button><p>Hora y media</p>';
    expect(englishTexts(div).length).toBe(2);
  });
});
