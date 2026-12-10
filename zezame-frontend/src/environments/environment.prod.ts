// Origen público de la API (p. ej. https://api.tudominio.com), fijado al construir:
//   ng build --configuration=production --define "ZEZAME_API_ORIGIN='https://api.tudominio.com'"
// El Dockerfile lo toma del argumento API_ORIGIN (en docker-compose, PUBLIC_API_URL).
// Sin definir: mismo origen que el frontend (/api), para servir ambos detrás de un proxy.
declare const ZEZAME_API_ORIGIN: string | undefined;

const origin = (typeof ZEZAME_API_ORIGIN === 'string' ? ZEZAME_API_ORIGIN : '').trim().replace(/\/+$/, '');

export const environment = {
  production: true,
  apiUrl: `${origin}/api`,
  hubUrl: `${origin}/timehub`,
};
