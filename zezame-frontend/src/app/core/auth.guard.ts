import { inject, PLATFORM_ID } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { isPlatformBrowser } from '@angular/common';
import { map } from 'rxjs';
import { AuthService } from './services/auth.service';

/** Exige sesión. Espera a que se recupere la sesión de la cookie antes de decidir. */
export const authGuard: CanActivateFn = () => {
  // En SSR permitimos la navegación; la validación real la hace el cliente.
  if (!isPlatformBrowser(inject(PLATFORM_ID))) return true;
  const router = inject(Router);
  return inject(AuthService).resolvedUser$.pipe(map((u) => (u ? true : router.createUrlTree(['/main']))));
};
