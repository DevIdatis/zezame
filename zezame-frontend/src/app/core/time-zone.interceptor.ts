import { HttpInterceptorFn } from '@angular/common/http';
import { environment } from '../../environments/environment';

/** Zona horaria IANA del navegador (p. ej. «Europe/Madrid»), o null si no se puede saber. */
export function browserTimeZone(): string | null {
  try {
    return Intl.DateTimeFormat().resolvedOptions().timeZone || null;
  } catch {
    return null;
  }
}

/**
 * Envía la zona horaria del navegador a la API (cabecera X-Time-Zone) para que los informes
 * agrupen por días locales. Si el usuario fija una zona en su perfil, la API usa esa.
 */
export const timeZoneInterceptor: HttpInterceptorFn = (req, next) => {
  const tz = browserTimeZone();
  if (tz && req.url.startsWith(environment.apiUrl)) {
    req = req.clone({ setHeaders: { 'X-Time-Zone': tz } });
  }
  return next(req);
};
