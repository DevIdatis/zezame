import { TestBed } from '@angular/core/testing';
import { InstallPrompt, OnlineStatus, registerServiceWorker } from './pwa';

function fakePrompt(outcome: 'accepted' | 'dismissed') {
  const event = new Event('beforeinstallprompt', { cancelable: true }) as Event & {
    prompt: jasmine.Spy;
    userChoice: Promise<{ outcome: string }>;
  };
  event.prompt = jasmine.createSpy('prompt').and.resolveTo();
  event.userChoice = Promise.resolve({ outcome });
  return event;
}

describe('PWA: instalación (BL-39)', () => {
  let pwa: InstallPrompt;
  beforeEach(() => (pwa = TestBed.inject(InstallPrompt)));

  it('guarda el aviso del navegador y lo lanza desde nuestro botón', async () => {
    expect(pwa.canPrompt()).toBeFalse();
    const event = fakePrompt('accepted');
    window.dispatchEvent(event);
    expect(event.defaultPrevented).toBeTrue(); // sin la barra automática del navegador
    expect(pwa.canPrompt()).toBeTrue();
    expect(pwa.help()).toBe('prompt');

    expect(await pwa.install()).toBeTrue();
    expect(event.prompt).toHaveBeenCalledTimes(1);
    expect(pwa.canPrompt()).toBeFalse(); // el navegador solo deja usarlo una vez
    expect(await pwa.install()).toBeFalse();
  });

  it('si la persona cancela, devuelve false', async () => {
    window.dispatchEvent(fakePrompt('dismissed'));
    expect(await pwa.install()).toBeFalse();
  });

  it('al instalarla pasa a «ya instalada»', () => {
    window.dispatchEvent(fakePrompt('accepted'));
    window.dispatchEvent(new Event('appinstalled'));
    expect(pwa.installed()).toBeTrue();
    expect(pwa.canPrompt()).toBeFalse();
    expect(pwa.help()).toBe('installed');
  });

  it('en iPhone explica cómo añadirla desde Safari', () => {
    pwa.isIos.set(true);
    expect(pwa.help()).toBe('ios');
  });
});

describe('PWA: conexión (BL-39)', () => {
  it('sigue los eventos online/offline del navegador', () => {
    const status = TestBed.inject(OnlineStatus);
    window.dispatchEvent(new Event('offline'));
    expect(status.online()).toBeFalse();
    window.dispatchEvent(new Event('online'));
    expect(status.online()).toBeTrue();
  });
});

describe('PWA: registro del service worker (BL-39)', () => {
  function fakeWindow(opts: { secure: boolean; sw: boolean; ready?: boolean }) {
    const register = jasmine.createSpy('register').and.resolveTo({});
    const listeners: Record<string, () => void> = {};
    const win = {
      isSecureContext: opts.secure,
      navigator: opts.sw ? { serviceWorker: { register } } : {},
      document: { readyState: opts.ready === false ? 'loading' : 'complete' },
      addEventListener: (type: string, fn: () => void) => (listeners[type] = fn),
    } as unknown as Window;
    return { win, register, listeners };
  }

  it('registra /sw.js en un contexto seguro', () => {
    const { win, register } = fakeWindow({ secure: true, sw: true });
    registerServiceWorker(win);
    expect(register).toHaveBeenCalledOnceWith('/sw.js');
  });

  it('espera a que cargue la página para no competir con el arranque', () => {
    const { win, register, listeners } = fakeWindow({ secure: true, sw: true, ready: false });
    registerServiceWorker(win);
    expect(register).not.toHaveBeenCalled();
    listeners['load']();
    expect(register).toHaveBeenCalledTimes(1);
  });

  it('no hace nada sin https o sin soporte', () => {
    const insecure = fakeWindow({ secure: false, sw: true });
    registerServiceWorker(insecure.win);
    expect(insecure.register).not.toHaveBeenCalled();
    expect(() => registerServiceWorker(fakeWindow({ secure: true, sw: false }).win)).not.toThrow();
  });
});
