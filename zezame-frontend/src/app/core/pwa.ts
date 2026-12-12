import { DestroyRef, Injectable, PLATFORM_ID, computed, inject, isDevMode, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';

/** Evento de Chrome/Edge/Android para ofrecer la instalación (no está en los tipos del DOM). */
export interface BeforeInstallPromptEvent extends Event {
  prompt(): Promise<void>;
  userChoice: Promise<{ outcome: 'accepted' | 'dismissed' }>;
}

/**
 * BL-39: registra el service worker (public/sw.js). Solo en el navegador, en un contexto
 * seguro (https o localhost) y en producción; si falla, la web sigue funcionando igual.
 *
 * En desarrollo (`ng serve`) no se registra y se retira el que hubiera: los chunks de
 * desarrollo cambian de contenido sin cambiar de nombre (Vite reescribe sus importaciones con
 * `?v=hash`), y el service worker los serviría viejos tras reiniciar el servidor: F5 fallaba con
 * «504 Outdated Optimize Dep» y solo Ctrl+F5 (que salta el service worker) lo arreglaba.
 * Para probar la PWA en desarrollo (E2E, guía de verificación): `localStorage['zezame:pwa-dev'] = '1'`.
 */
export const PWA_DEV_FLAG = 'zezame:pwa-dev';

export function registerServiceWorker(win: Window = window, production = !isDevMode()): void {
  if (!('serviceWorker' in win.navigator) || !win.isSecureContext) return;
  if (!production && !devOptIn(win)) {
    unregisterServiceWorkers(win);
    return;
  }
  const register = () => win.navigator.serviceWorker.register('/sw.js').catch(() => undefined);
  if (win.document.readyState === 'complete') register();
  else win.addEventListener('load', register, { once: true });
}

function devOptIn(win: Window): boolean {
  try {
    return win.localStorage?.getItem(PWA_DEV_FLAG) === '1';
  } catch {
    return false; // almacenamiento bloqueado
  }
}

/** Retira los service workers de este origen y borra sus cachés (solo las de Zezame). */
function unregisterServiceWorkers(win: Window): void {
  win.navigator.serviceWorker
    .getRegistrations()
    .then((regs) => Promise.all(regs.map((r) => r.unregister())))
    .catch(() => undefined);
  win.caches
    ?.keys()
    .then((keys) => Promise.all(keys.filter((k) => k.startsWith('zezame-')).map((k) => win.caches.delete(k))))
    .catch(() => undefined);
}

export type InstallHelp = 'installed' | 'prompt' | 'ios' | 'manual';

/**
 * BL-39: instalación de la app. Guarda el aviso de instalación del navegador para lanzarlo
 * desde un botón propio y sabe si ya se está usando la app instalada.
 */
@Injectable({ providedIn: 'root' })
export class InstallPrompt {
  private readonly browser = isPlatformBrowser(inject(PLATFORM_ID));
  private deferred: BeforeInstallPromptEvent | null = null;

  readonly canPrompt = signal(false);
  readonly installed = signal(false);
  readonly isIos = signal(false);
  /** Qué ayuda mostrar: ya instalada, botón, instrucciones de Safari o del menú del navegador. */
  readonly help = computed<InstallHelp>(() =>
    this.installed() ? 'installed' : this.canPrompt() ? 'prompt' : this.isIos() ? 'ios' : 'manual',
  );

  constructor() {
    if (!this.browser) return;
    const nav = window.navigator as Navigator & { standalone?: boolean };
    this.installed.set(window.matchMedia?.('(display-mode: standalone)').matches || nav.standalone === true);
    // iPadOS se presenta como Mac: se distingue por la pantalla táctil.
    this.isIos.set(/iphone|ipad|ipod/i.test(nav.userAgent) || (/macintosh/i.test(nav.userAgent) && nav.maxTouchPoints > 1));

    const onPrompt = (e: Event) => {
      e.preventDefault(); // sin la barra automática: se ofrece con nuestro botón
      this.deferred = e as BeforeInstallPromptEvent;
      this.canPrompt.set(true);
    };
    const onInstalled = () => {
      this.deferred = null;
      this.canPrompt.set(false);
      this.installed.set(true);
    };
    window.addEventListener('beforeinstallprompt', onPrompt);
    window.addEventListener('appinstalled', onInstalled);
    inject(DestroyRef).onDestroy(() => {
      window.removeEventListener('beforeinstallprompt', onPrompt);
      window.removeEventListener('appinstalled', onInstalled);
    });
  }

  /** Abre el diálogo de instalación del navegador. true si la persona la instala. */
  async install(): Promise<boolean> {
    const event = this.deferred;
    if (!event) return false;
    this.deferred = null; // el navegador solo deja usarlo una vez
    this.canPrompt.set(false);
    await event.prompt();
    const { outcome } = await event.userChoice;
    return outcome === 'accepted';
  }
}

/** BL-39: si hay conexión, para avisar de que los cambios no se pueden guardar sin red. */
@Injectable({ providedIn: 'root' })
export class OnlineStatus {
  readonly online = signal(true);

  constructor() {
    if (!isPlatformBrowser(inject(PLATFORM_ID))) return;
    this.online.set(window.navigator.onLine);
    const on = () => this.online.set(true);
    const off = () => this.online.set(false);
    window.addEventListener('online', on);
    window.addEventListener('offline', off);
    inject(DestroyRef).onDestroy(() => {
      window.removeEventListener('online', on);
      window.removeEventListener('offline', off);
    });
  }
}
