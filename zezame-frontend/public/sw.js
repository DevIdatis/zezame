/*
 * Service worker de Zezame (BL-39): hace la aplicación instalable y le da una página
 * «Sin conexión». Deliberadamente conservador:
 *  - Nunca toca la API ni nada de otro origen: los datos (horas, equipo, sesión) no se guardan
 *    en caché y siempre llegan frescos del servidor.
 *  - Las páginas van siempre a la red; solo si no hay conexión se muestra /offline.html.
 *  - Guarda en caché los ficheros estáticos con hash en el nombre (no cambian nunca) y los
 *    iconos, para que la app instalada arranque rápido.
 * Para retirarlo en caliente: publicar un sw.js que llame a self.registration.unregister().
 */
const VERSION = 'v3'; // v2: colores de IDATIS · v3: logo nuevo
const STATIC_CACHE = `zezame-static-${VERSION}`;
const OFFLINE_URL = '/offline.html';
const PRECACHE = [OFFLINE_URL, '/icons/icon-192.png', '/favicon.ico', '/logo.svg'];
const MAX_ENTRIES = 150;
// main-ABCD1234.js, chunk-ABCD1234.js, styles-ABCD1234.css, media/fuente-ABCD1234.woff2…
const HASHED = /-[A-Z0-9]{8}\.(?:js|css|woff2?|ttf|png|jpe?g|svg|webp)$/;

self.addEventListener('install', (event) => {
  event.waitUntil(caches.open(STATIC_CACHE).then((cache) => cache.addAll(PRECACHE)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches
      .keys()
      .then((keys) => Promise.all(keys.filter((k) => k.startsWith('zezame-') && k !== STATIC_CACHE).map((k) => caches.delete(k))))
      .then(() => self.clients.claim()),
  );
});

async function trim(cache) {
  const keys = await cache.keys();
  for (const key of keys.slice(0, Math.max(0, keys.length - MAX_ENTRIES))) await cache.delete(key);
}

async function cacheFirst(request) {
  const cache = await caches.open(STATIC_CACHE);
  const hit = await cache.match(request);
  if (hit) return hit;
  const response = await fetch(request);
  if (response.ok && response.type === 'basic') {
    await cache.put(request, response.clone());
    trim(cache);
  }
  return response;
}

self.addEventListener('fetch', (event) => {
  const { request } = event;
  if (request.method !== 'GET') return;
  const url = new URL(request.url);
  if (url.origin !== self.location.origin || url.pathname.startsWith('/api/')) return;

  if (request.mode === 'navigate') {
    event.respondWith(fetch(request).catch(() => caches.match(OFFLINE_URL)));
    return;
  }
  if (HASHED.test(url.pathname) || url.pathname.startsWith('/icons/')) {
    event.respondWith(cacheFirst(request));
  }
});
