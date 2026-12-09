import { HttpErrorResponse } from '@angular/common/http';

/** Mensaje legible de un error de la API ({ message }) con texto alternativo. */
export function apiErrorMessage(err: unknown, fallback: string): string {
  if (err instanceof HttpErrorResponse) {
    if (err.status === 0) return 'No se pudo conectar con el servidor. Revisa tu conexión.';
    const message = (err.error as { message?: unknown } | null)?.message;
    if (typeof message === 'string' && message.trim()) return message;
  }
  return fallback;
}
