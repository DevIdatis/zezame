import { Component, afterNextRender, signal } from '@angular/core';
import { RouterLink } from '@angular/router';

export const COOKIE_NOTICE_KEY = 'zezame_cookie_notice';

/**
 * Aviso informativo de cookies. Solo se usan cookies técnicas (exentas de consentimiento,
 * art. 22.2 LSSI), así que no hay botones de aceptar/rechazar: basta informar una vez.
 */
@Component({
  selector: 'app-cookie-notice',
  imports: [RouterLink],
  template: `
    @if (visible()) {
      <div
        role="region"
        aria-label="Aviso de cookies"
        class="fixed bottom-4 inset-x-4 md:left-auto md:right-6 md:max-w-md z-[60] bg-popover border border-border/60 rounded-2xl shadow-2xl p-4 text-sm"
      >
        <p class="mb-3">
          Solo usamos cookies técnicas, necesarias para iniciar sesión y recordar tus preferencias. No usamos cookies
          de analítica ni de publicidad.
          <a routerLink="/legal/cookies" class="text-coral underline">Más información</a>
        </p>
        <div class="flex justify-end">
          <button type="button" (click)="dismiss()" class="btn-primary px-4 py-2 text-sm">Entendido</button>
        </div>
      </div>
    }
  `,
})
export class CookieNotice {
  readonly visible = signal(false);

  constructor() {
    afterNextRender(() => {
      try {
        this.visible.set(localStorage.getItem(COOKIE_NOTICE_KEY) !== '1');
      } catch {
        this.visible.set(false);
      }
    });
  }

  dismiss(): void {
    this.visible.set(false);
    try {
      localStorage.setItem(COOKIE_NOTICE_KEY, '1');
    } catch {
      /* almacenamiento no disponible: el aviso volverá a salir */
    }
  }
}
