import { TestBed } from '@angular/core/testing';
import { testProviders } from '../../../../../../testing/test-providers';
import { InstallPrompt } from '../../../../../core/pwa';
import { InstallApp } from './install-app';

describe('Instalar la app en Ajustes (BL-39)', () => {
  function render(setup: (pwa: InstallPrompt) => void) {
    TestBed.configureTestingModule({ providers: [...testProviders] });
    const pwa = TestBed.inject(InstallPrompt);
    setup(pwa);
    const fixture = TestBed.createComponent(InstallApp);
    fixture.detectChanges();
    return { fixture, pwa, el: fixture.nativeElement as HTMLElement };
  }

  it('con aviso del navegador muestra el botón y lo lanza', async () => {
    const { fixture, pwa, el } = render((p) => p.canPrompt.set(true));
    const install = spyOn(pwa, 'install').and.resolveTo(false);
    const button = el.querySelector('button')!;
    expect(button.textContent).toContain('Instalar la app');
    button.click();
    await fixture.whenStable();
    fixture.detectChanges();
    expect(install).toHaveBeenCalled();
    expect(el.querySelector('[role="status"]')!.textContent).toContain('Has cancelado la instalación');
  });

  it('en iPhone explica los pasos de Safari', () => {
    const { el } = render((p) => p.isIos.set(true));
    expect(el.querySelector('button')).toBeNull();
    expect(el.textContent).toContain('Añadir a pantalla de inicio');
  });

  it('si ya está instalada lo dice', () => {
    const { el } = render((p) => p.installed.set(true));
    expect(el.textContent).toContain('Ya estás usando la app instalada');
  });

  it('en otros navegadores indica el menú', () => {
    const { el } = render(() => undefined);
    expect(el.textContent).toContain('Instalar Zezame');
  });
});
