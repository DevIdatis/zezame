import { inject, PLATFORM_ID } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { CanActivateFn, Router } from '@angular/router';
import { filter, first, map } from 'rxjs';
import { AuthService } from './services/auth.service';

/**
 * Rutas de administración de plataforma. Solo experiencia de usuario: la API exige
 * el permiso leído de la base de datos en cada petición.
 */
export const platformAdminGuard: CanActivateFn = () => {
  if (!isPlatformBrowser(inject(PLATFORM_ID))) return true;
  const router = inject(Router);
  return inject(AuthService).currentUser$.pipe(
    filter((u) => u !== undefined),
    first(),
    map((u) => (u?.isPlatformAdmin ? true : router.createUrlTree(u ? ['/dashboard'] : ['/main']))),
  );
};

/** El área de organización no sirve a un administrador de plataforma sin organización: va a su panel. */
export const organizationMemberGuard: CanActivateFn = () => {
  if (!isPlatformBrowser(inject(PLATFORM_ID))) return true;
  const router = inject(Router);
  return inject(AuthService).currentUser$.pipe(
    filter((u) => u !== undefined),
    first(),
    map((u) => (u?.isPlatformAdmin && !u.organizationId ? router.createUrlTree(['/platform']) : true)),
  );
};
