import { inject, PLATFORM_ID } from '@angular/core';
import { isPlatformBrowser } from '@angular/common';
import { CanActivateFn, Router } from '@angular/router';
import { map } from 'rxjs';
import { AuthService } from './services/auth.service';
import { OrganizationRole } from './enum/organization-role.enum';

/**
 * Oculta rutas a quien no tiene el rol mínimo (experiencia de usuario). No es una
 * medida de seguridad: la API rechaza igualmente las peticiones no autorizadas.
 */
export const minRoleGuard =
  (minRole: OrganizationRole): CanActivateFn =>
  () => {
    if (!isPlatformBrowser(inject(PLATFORM_ID))) return true;
    const router = inject(Router);
    return inject(AuthService).resolvedUser$.pipe(
      map((u) => (u && u.role >= minRole ? true : router.createUrlTree(['/dashboard']))),
    );
  };
