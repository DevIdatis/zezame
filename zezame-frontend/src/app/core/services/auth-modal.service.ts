import { Injectable, signal } from '@angular/core';

/** Abre el modal de acceso/registro de la landing desde cualquier sección (navbar, hero, CTA, precios). */
@Injectable({ providedIn: 'root' })
export class AuthModalService {
  readonly mode = signal<'login' | 'signup' | null>(null);

  openLogin(): void {
    this.mode.set('login');
  }

  openSignUp(): void {
    this.mode.set('signup');
  }

  close(): void {
    this.mode.set(null);
  }
}
