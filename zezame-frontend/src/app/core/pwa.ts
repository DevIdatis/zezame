import { DestroyRef, Injectable, PLATFORM_ID, computed, inject, signal } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';

/** Evento de Chrome/Edge/Android para ofrecer la instalación (no está en los tipos del DOM). */
export interface BeforeInstallPromptEvent extends Event {
  prompt(): Promise<void>;
  userChoice: Promise<{ outcome: 'accepted' | 'dismissed' }>;
}

/**
 * BL-39: registra el service worker (public/sw.js). Solo en el navegador y en un contexto
 * seguro (https o localhost); si falla, la web sigue funcionando igual.
 */
export function registerServiceWorker(win: Window = window): void {
  if (!('serviceWorker' in win.navigator) || !win.isSecureContext) return;
  const register = () => win.navigator.serviceWorker.register('/sw.js').catch(() => undefined);
  if (win.document.readyState === 'complete') register();
  else win.addEventListener('load', register, { once: true });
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
