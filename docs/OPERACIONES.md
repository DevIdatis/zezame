# Operación en producción — Zezame

Guía para desplegar, vigilar y recuperar Zezame. Cubre BL-22 del roadmap (MA-12, MA-17, INC-21).
Lo marcado con ☐ requiere acceso a producción y hay que hacerlo y comprobarlo allí.

---

## 1. Lista de comprobación antes de abrir al público

### Lo que la API comprueba sola al arrancar (si falla, no arranca)

| Comprobación | Variable |
|---|---|
| `FrontendUrl` es una URL **https** pública (no `localhost`) | `FRONTEND_URL` |
| Clave JWT de al menos 32 caracteres | `JWT_KEY` |
| Email real con Resend y su clave | `RESEND_APITOKEN` |
| Redes/IPs de proxy con formato válido | `REVERSE_PROXY_NETWORKS`, `REVERSE_PROXY_IPS` |

El build del frontend falla si no se indica la URL de la API (`PUBLIC_API_URL` → argumento `API_ORIGIN`).

### Lo que avisa en el log (arranca, pero hay que revisarlo)

- `ReverseProxy no configurado` — detrás de un proxy, todos los usuarios compartirían el límite de peticiones.
- `Stripe sin SecretKey o WebhookSecret` — los planes de pago no funcionarán.
- `TwoFactor:EncryptionKey no definida` — la verificación en dos pasos funciona, pero su clave se deriva de `JWT_KEY`. Define `TWO_FACTOR_KEY` (32+ caracteres) **antes** de que nadie la active y no la cambies después: cambiarla obliga a todos a volver a activarla.
- `Stripe usa una clave de PRUEBAS` — no se cobrará de verdad.

### Lo que hay que comprobar a mano en producción

- ☐ `PUBLIC_API_URL` es la URL https pública de la API y el navegador no muestra errores de CORS.
- ☐ `FRONTEND_URL` coincide exactamente con el origen del frontend (CORS y enlaces de los emails).
- ☐ HTTPS con certificado válido en frontend y API (el proxy termina TLS; la API envía HSTS).
- ☐ Swagger **no** responde (`/swagger` → 404). Solo se activa con `ASPNETCORE_ENVIRONMENT=Development`.
- ☐ Un email real llega (recuperar contraseña) y su enlace abre la pantalla correcta.
- ☐ El remitente (`Email:From`) es un dominio verificado en Resend, con SPF y DKIM.
- ☐ Webhook de Stripe apuntando a `https://<api>/api/billing/webhook` con su secreto.
- ☐ El puerto de PostgreSQL no es accesible desde Internet (en compose solo escucha en `127.0.0.1`).
- ☐ La primera copia de seguridad se ha hecho **y restaurado** (sección 4).

---

## 2. Comprobaciones de salud

| Ruta | Para qué | Respuesta |
|---|---|---|
| `GET /health/live` | El proceso responde (reinicios automáticos) | `200 Healthy` |
| `GET /health/ready` | Base de datos y envío de emails | `200 Healthy`, `200 Degraded` o `503 Unhealthy` |

- **Unhealthy (503)**: la API no llega a la base de datos. Hay que actuar ya.
- **Degraded (200)**: el **último envío de email falló** y no ha habido uno correcto después.
  La API funciona, pero no llegan recuperaciones de contraseña, invitaciones ni verificaciones.

Son públicas y no muestran datos personales: solo estado, contadores y fechas. No cuentan para el límite de peticiones.

### Monitorización externa recomendada

- ☐ Un servicio de disponibilidad (UptimeRobot, Better Stack, Uptime Kuma…) que consulte
  `https://<api>/health/ready` cada minuto. Debe alertar si el código no es 200 **o** si el cuerpo contiene `"Degraded"`.
- ☐ Otro chequeo a la página principal del frontend.

---

## 3. Logs y alertas

En `Production` la API escribe **un JSON por línea** en la salida estándar (`docker compose logs backend`),
listo para Loki, CloudWatch, Datadog o similares. Nunca se registran cuerpos de email (contienen
enlaces con tokens de un solo uso) ni contraseñas.

Alertas recomendadas (☐ configurar en el agregador de logs):

| Alerta | Condición |
|---|---|
| Email fallido | `EventId.Id = 5001` (`EmailDeliveryFailed`) |
| Errores del servidor | `LogLevel = Error` desde `GlobalExceptionMiddleware` (respuestas 500) |
| Ataques de fuerza bruta | Muchas respuestas `429` en `/api/auth/*` |

**Seguimiento de errores (Sentry o similar):** no está integrado. Hace falta una cuenta y su DSN.
Para añadirlo: paquete `Sentry.AspNetCore` en la API (`UseSentry` con la DSN en una variable de entorno)
y `@sentry/angular` en el frontend. Mientras tanto, la alerta de errores de la tabla cubre los 500.

---

## 4. Copias de seguridad

### Copia diaria

Desde la máquina del despliegue (formato comprimido de `pg_dump`, restaurable con `pg_restore`):

```bash
mkdir -p backups
docker compose exec -T db sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' \
  > "backups/zezame-$(date +%F).dump"
```

- ☐ Programarla a diario (cron o tarea programada) y guardar **fuera** del servidor
  (almacenamiento de objetos con cifrado). Conservar 7 diarias, 4 semanales y 12 mensuales.
- ☐ Alertar si una copia pesa 0 bytes o si el comando falla.
- Si el proveedor ofrece PostgreSQL gestionado con copias automáticas y recuperación a un momento dado, mejor aún.
  Aun así, la prueba de restauración sigue siendo necesaria.

### Prueba de restauración (mensual)

Una copia que no se ha restaurado no está verificada. Se restaura en un contenedor **aparte**, nunca sobre la base de producción:

```bash
docker run -d --name zezame-restore-test -e POSTGRES_PASSWORD=restore-test postgres:18
sleep 5
docker exec -i zezame-restore-test createdb -U postgres zezame_restore
docker exec -i zezame-restore-test pg_restore -U postgres -d zezame_restore --no-owner < backups/zezame-AAAA-MM-DD.dump
docker exec zezame-restore-test psql -U postgres -d zezame_restore -c \
  'select (select count(*) from organizations) orgs, (select count(*) from users) users, (select max(starttime) from time_entries) ultimo_registro;'
docker rm -f zezame-restore-test
```

Comprobar que los recuentos son coherentes con producción y que el último registro es del día de la copia.
☐ Apuntar la fecha y el resultado de cada prueba.

### Recuperación ante desastre (resumen)

1. Parar la API (`docker compose stop backend`).
2. Restaurar la última copia buena en la base de producción (o en una nueva y cambiar la cadena de conexión).
3. Arrancar el migrador y la API (`docker compose up -d`). El migrador aplica las migraciones que falten.
4. Revisar `/health/ready` y entrar con una cuenta de prueba.

---

## 5. Variables nuevas (BL-22)

| Variable (`.env`) | Uso |
|---|---|
| `PUBLIC_API_URL` | URL pública de la API para el navegador; se fija al **construir** la imagen del frontend (cambiarla obliga a reconstruirla) |
| `REVERSE_PROXY_NETWORKS` | Redes CIDR del proxy de confianza, p. ej. la red Docker `172.18.0.0/16` |
| `REVERSE_PROXY_IPS` | IPs concretas del proxy de confianza |

Para la red Docker del proxy: `docker network inspect zezame_zezame-network` → `Subnet`.

## App instalable (PWA, BL-39)

- Ficheros en `zezame-frontend/public/`: `manifest.webmanifest`, `sw.js`, `offline.html` e `icons/`.
  El servidor (`src/server.ts`) los sirve con `Cache-Control: no-cache` (salvo los iconos), así
  que una versión nueva llega a los usuarios en su siguiente visita.
- El service worker **no guarda en caché datos**: no toca `/api/` ni otros orígenes, y las
  páginas van siempre a la red. Solo guarda los ficheros estáticos con hash y los iconos, y muestra
  `offline.html` si no hay conexión.
- Requiere https (o `localhost`). Con http no se registra y la web funciona igual, sin instalación.
- **Para retirarlo** si diera problemas: publicar un `sw.js` que solo haga
  `self.addEventListener('install', () => self.skipWaiting());` y
  `self.addEventListener('activate', () => self.registration.unregister());`.
  Los navegadores lo recogen en la siguiente visita.
- Si cambian los iconos, cambia también su nombre (se sirven con caché de un año).
