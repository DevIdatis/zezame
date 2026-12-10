/**
 * BL-39: el manifiesto y el service worker que se publican (carpeta public/) son válidos.
 * Karma sirve esos ficheros igual que el servidor de la app.
 */
describe('PWA: ficheros publicados (BL-39)', () => {
  it('el manifiesto tiene lo que piden los navegadores para instalar', async () => {
    const res = await fetch('/manifest.webmanifest');
    expect(res.ok).toBeTrue();
    const m = await res.json();
    expect(m.name).toContain('Zezame');
    expect(m.short_name).toBe('Zezame');
    expect(m.lang).toBe('es');
    expect(m.start_url).toBe('/dashboard');
    expect(m.display).toBe('standalone');
    const sizes = (m.icons as { sizes: string; purpose: string }[]).map((i) => `${i.sizes}:${i.purpose}`);
    expect(sizes).toEqual(jasmine.arrayContaining(['192x192:any', '512x512:any', '512x512:maskable']));
  });

  it('el service worker no guarda en caché la API ni otros orígenes', async () => {
    const sw = await (await fetch('/sw.js')).text();
    expect(sw).toContain("url.pathname.startsWith('/api/')");
    expect(sw).toContain('url.origin !== self.location.origin');
    expect(sw).toContain("'/offline.html'");
    const offline = await fetch('/offline.html');
    expect(offline.ok).toBeTrue();
    expect(await offline.text()).toContain('Sin conexión');
  });
});
