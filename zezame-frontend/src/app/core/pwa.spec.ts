import { TestBed } from '@angular/core/testing';
import { InstallPrompt, OnlineStatus, PWA_DEV_FLAG, registerServiceWorker } from './pwa';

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
  function fakeWindow(opts: { secure: boolean; sw: boolean; ready?: boolean; devFlag?: boolean }) {
    const register = jasmine.createSpy('register').and.resolveTo({});
    const unregister = jasmine.createSpy('unregister').and.resolveTo(true);
    const getRegistrations = jasmine.createSpy('getRegistrations').and.resolveTo([{ unregister }]);
    const deleteCache = jasmine.createSpy('delete').and.resolveTo(true);
    const listeners: Record<string, () => void> = {};
    const win = {
      isSecureContext: opts.secure,
      navigator: opts.sw ? { serviceWorker: { register, getRegistrations } } : {},
      localStorage: { getItem: (k: string) => (opts.devFlag && k === PWA_DEV_FLAG ? '1' : null) },
      caches: { keys: () => Promise.resolve(['zezame-static-v1', 'otra-app']), delete: deleteCache },
      document: { readyState: opts.ready === false ? 'loading' : 'complete' },
      addEventListener: (type: string, fn: () => void) => (listeners[type] = fn),
    } as unknown as Window;
    return { win, register, unregister, deleteCache, listeners };
  }

  it('registra /sw.js en un contexto seguro', () => {
    const { win, register } = fakeWindow({ secure: true, sw: true });
    registerServiceWorker(win, true);
    expect(register).toHaveBeenCalledOnceWith('/sw.js');
  });

  it('espera a que cargue la página para no competir con el arranque', () => {
    const { win, register, listeners } = fakeWindow({ secure: true, sw: true, ready: false });
    registerServiceWorker(win, true);
    expect(register).not.toHaveBeenCalled();
    listeners['load']();
    expect(register).toHaveBeenCalledTimes(1);
  });

  it('no hace nada sin https o sin soporte', () => {
    const insecure = fakeWindow({ secure: false, sw: true });
    registerServiceWorker(insecure.win, true);
    expect(insecure.register).not.toHaveBeenCalled();
    expect(() => registerServiceWorker(fakeWindow({ secure: true, sw: false }).win, true)).not.toThrow();
  });

  it('en desarrollo no lo registra y retira el que hubiera, con sus cachés', async () => {
    const { win, register, unregister, deleteCache } = fakeWindow({ secure: true, sw: true });
    registerServiceWorker(win, false);
    await new Promise((r) => setTimeout(r));
    expect(register).not.toHaveBeenCalled();
    expect(unregister).toHaveBeenCalledTimes(1);
    expect(deleteCache).toHaveBeenCalledOnceWith('zezame-static-v1');
  });

  it('en desarrollo se puede activar a propósito para probar la PWA', () => {
    const { win, register, unregister } = fakeWindow({ secure: true, sw: true, devFlag: true });
    registerServiceWorker(win, false);
    expect(register).toHaveBeenCalledOnceWith('/sw.js');
    expect(unregister).not.toHaveBeenCalled();
  });
});
