# Arquitectura y decisiones técnicas

## Capas (backend)

| Proyecto | Responsabilidad |
|---|---|
| `Zezame.Domain` | Entidades e interfaces (repositorios, `ITenantContext`, `IUnitOfWork`). Sin dependencias. |
| `Zezame.Infrastructure` | EF Core + Npgsql, `ZezameDbContext`, repositorios, `UnitOfWork`, migraciones. |
| `Zezame.Api` | Controladores, servicios de aplicación, middleware, validación (FluentValidation), email, SignalR. |
| `Zezame.Migrator` | Aplica las migraciones (servicio de corta duración en Docker). |
| `Zezame.Tests` | Tests de integración: API real + PostgreSQL desechable (Testcontainers). |

Los errores de negocio se lanzan como excepciones tipadas (`NotFoundException` → 404,
`ForbiddenException` → 403, `ConflictException` → 409, `UnauthorizedException` → 401,
`InvalidOperationException` → 400). `GlobalExceptionMiddleware` las traduce a
`{ statusCode, message, traceId }`. Los errores de validación usan el mismo formato y añaden `errors`
por campo.

## Autenticación y sesión

- **Access token JWT** de 15 min (`Jwt:AccessTokenMinutes`), validando la caducidad con un margen de 30 s.
  El JWT solo **identifica** al usuario (`sub`). Los claims de rol y organización que lleva sirven
  únicamente para la interfaz.
- **Refresh token** opaco de 7 días. Solo se guarda su hash. Rota en cada uso y, si se reutiliza un token
  ya revocado, se revocan todas las sesiones del usuario.
- **Dónde viaja cada token:** el refresh token va en la cookie `zezame_rt` (HttpOnly, Secure,
  `Path=/api/auth`), nunca en el cuerpo de la respuesta, así que un XSS no puede robarlo. El access token se
  guarda solo en memoria: al recargar la página, Angular pide uno nuevo con la cookie (`AuthService.restoreSession`)
  y los guards esperan a esa respuesta (`resolvedUser$`). Los clientes sin navegador pueden seguir mandando el
  refresh token en el cuerpo.
- **CSRF:** `refresh` y `logout` con cookie exigen `X-Requested-With: XMLHttpRequest`. Un formulario de otro
  sitio no puede añadir esa cabecera, y CORS solo deja enviarla al frontend configurado.
- **SameSite** (`Auth:RefreshCookieSameSite`): `Strict` por defecto, con frontend y API en HTTPS bajo el mismo
  dominio (p. ej. `app.` y `api.`). En desarrollo es `None`: `http://localhost:4200` y
  `https://localhost:7107` son sitios distintos para el navegador y la cookie no viajaría. Si en producción
  van en dominios distintos, hay que usar `None` también, y la protección CSRF recae en la cabecera.
- **Bloqueo por cuenta:** 5 fallos seguidos bloquean el login 15 min (429). Un acierto pone el contador a cero
  y restablecer la contraseña desbloquea.
- **`TenantResolutionMiddleware`** (después de la autenticación y **antes** de la autorización) lee de la BD,
  por clave primaria, el usuario de cada petición autenticada:
  - si el usuario no existe o está desactivado, o su organización está desactivada → **401**;
  - sustituye los claims de rol por el **rol vigente**, así que las policies `RequireManager`,
    `RequireAdmin` y `RequireOwner` usan siempre el dato real;
  - fija `ITenantContext.CurrentOrganizationId` con la organización real.

  > **Decisión (2026-12-09):** antes el tenant y el rol salían del JWT y el token no caducaba nunca
  > (`ValidateLifetime=false`). Ahora una desactivación o un cambio de rol se aplican en la siguiente
  > petición. Coste: una consulta por clave primaria en cada petición autenticada, asumible.

## Multi-tenancy

- `Project`, `Activity` y `TimeEntry` tienen *query filter* por `OrganizationId == tenant`, que
  **bloquea por defecto**: sin tenant no devuelven nada.
- `User`, `Invitation`, `Notification`, `RefreshToken` y `UserToken` solo tienen filtro de borrado lógico,
  porque se consultan antes de autenticar (login, aceptar invitación, reset). Su aislamiento lo aplican
  los servicios con métodos explícitos como `GetInOrganizationAsync(orgId, id)`.
- Las escrituras validan que todo identificador recibido pertenezca a la organización
  (`AuthorizationService.EnsureCanAccessProjectAsync` siempre carga el proyecto filtrado por tenant,
  también para Admin y Owner). Un recurso de otra organización responde 404 y no se confirma su existencia.

## Roles de organización

`Employee (0) < Manager (1) < Admin (2) < Owner (3)`. Las reglas están en `Security/RolePolicy.cs`:

- Solo Admin y Owner administran personas, y solo sobre roles **estrictamente inferiores** al suyo.
- El rol Owner nunca se asigna por cambio de rol ni por invitación, solo con
  `POST /api/members/transfer-ownership`: el Owner pasa a Admin y el destinatario a Owner.
- Nadie se modifica a sí mismo desde la gestión de miembros, y el Owner no puede ser modificado ni desactivado.
- Angular replica estas reglas (`AuthorizationService.canManageRole`) **solo para decidir qué se muestra**.

## Administración de plataforma

- `User.IsPlatformAdmin` sin organización (`OrganizationId = null`). Sin rol de organización: las políticas
  de rol fallan y los query filters de tenant no devuelven nada, así que no puede usar el área de organización.
- `TenantResolutionMiddleware` añade el claim `platform_admin` solo si la BD lo dice y borra cualquier claim
  equivalente del token. La política `RequirePlatformAdmin` exige ese claim.
- `PlatformRepository` es el único sitio que cruza organizaciones a propósito. Para proyectos y tiempos ignora
  el filtro de tenant **solo para contar**.
- Cada escritura (`PlatformService`) se hace en una transacción con bloqueo de la organización y deja su registro
  en `PlatformAuditLog`. Si falla la auditoría, el cambio se revierte.

## Plazas (límite de usuarios)

- El límite sale del **plan en vigor** (`SubscriptionService.GetEntitlementAsync`):
  `Subscription.Seats` (plazas contratadas o asignadas) o, si es null, `Plan.MaxSeats` (null = ilimitadas).
  Si la suscripción no está en vigor (`Canceled`, `Incomplete`) o no existe, se aplica el plan gratuito.
  `PastDue` mantiene el plan durante el periodo de gracia del proveedor.
- **Ocupan plaza** los usuarios activos y las invitaciones pendientes y vigentes, que la reservan.
  Las invitaciones caducadas o revocadas no ocupan plaza.
- Invitar, renovar una invitación caducada o reactivar un usuario exige `activos + pendientes < límite`.
- Aceptar consume la plaza que la propia invitación reservaba, así que solo exige `activos < límite`.
  Esto cubre el caso de que el límite se haya reducido después de invitar.
- **Concurrencia:** estas operaciones se ejecutan en `IUnitOfWork.ExecuteInTransactionAsync` tras
  `IOrganizationRepository.LockAsync(orgId)` (`SELECT … FOR UPDATE` sobre la organización). Las peticiones
  simultáneas de la misma organización se serializan. Lo verifican los tests
  `Concurrent_invitations_cannot_both_take_the_last_seat` y
  `Concurrent_acceptances_of_the_same_token_create_a_single_user`.

## Planes y suscripciones

- `Plan` es el catálogo global, sin tenant. `Subscription` es 1:1 con `Organization`, con índice único por organización.
- Los derechos se calculan siempre en el backend a partir de la suscripción. Angular solo los muestra.
- `ChangePlanAsync` bloquea la organización igual que las operaciones de plazas, así que un cambio de plan y una
  invitación simultáneos se serializan.
- Bajar de plan nunca desactiva usuarios (decisión 2026-12-09): solo bloquea crecer mientras `overLimit`.
- Los cambios de plan llegan solo por el proveedor de pagos o por la administración de plataforma (Fase 9).
  No existe un endpoint para cambiar de plan sin pagar.

## Pagos (Stripe)

- `IPaymentGateway` aísla a Stripe (`StripePaymentGateway`). Los tests usan una pasarela simulada con la
  verificación de firma real.
- **Fuente de verdad: Stripe.** `PaymentService.HandleWebhookAsync` verifica la firma, toma el id de la
  suscripción del evento y la **relee de Stripe** antes de aplicar nada. Nunca se confía en el contenido del
  evento ni en lo que diga el navegador al volver del checkout.
- La organización se identifica por `metadata.organization_id`, que se fija al crear el checkout.
- Las plazas cobradas mandan sobre el máximo del catálogo (`EnforceSeatMaximum = false` en la sincronización).
- Los errores de Stripe en acciones del usuario se registran con detalle y se devuelven como 503 con un mensaje
  genérico. En el webhook se propagan (500), para que Stripe reintente.
- Configuración: la clave secreta (`ApiKeys:Stripe` o `Stripe:SecretKey`) y `Stripe:WebhookSecret` como secretos (user-secrets o variables de entorno);
  `Stripe:Products` y `Stripe:AutomaticTax` en `appsettings.{Entorno}.json` (los de pruebas están en
  `appsettings.Development.json`). `AutomaticTax` exige tener Stripe Tax activo en la cuenta.

## Email

- `IEmailSender.SendAsync(OutgoingEmail)` tiene dos implementaciones:
  - `ResendEmailSender`: producción.
  - `LogEmailSender`: desarrollo y tests. Escribe el texto en el log y **no se permite en Production**.
- Proveedor: `Email:Provider` (`Resend` | `Log`). Si no se indica, se usa Resend cuando existe
  `RESEND_APITOKEN` y Log en otro caso.
- Las plantillas (`Email/EmailTemplates.cs`) escapan todo valor dinámico con `HtmlEncode`.
- El envío es best-effort: un fallo se registra (sin el cuerpo, que lleva el token) y no rompe la
  operación. En invitaciones la API devuelve `emailSent`.

## Varias organizaciones con el mismo email: cuentas enlazadas (BL-37)

Sustituye a la decisión D1 («un email, una organización»). Cada cuenta (`User`) sigue perteneciendo a
**una** organización (`User.OrganizationId`), y el tenant, el rol y el estado se siguen leyendo de esa fila
en cada petición (`TenantResolutionMiddleware`): el aislamiento entre organizaciones no cambia. Lo nuevo es
que un mismo email puede tener una cuenta en cada organización (índice único `email + organizationid`),
por ejemplo un consultor o una gestoría que trabaja para varios clientes.

- **Qué comparten las cuentas del email** (`LinkedAccountService`): la contraseña (cambiarla o
  restablecerla la cambia en todas y cierra sus demás sesiones), el contador de intentos fallidos y el
  bloqueo, y la verificación del email.
- **Qué es de cada cuenta:** rol, jornada, registros, avisos, foto, cumpleaños, verificación en dos pasos y
  baja RGPD. Cada empresa sigue siendo responsable solo de los datos de su cuenta.
- **Cómo se enlazan:** solo demostrando la contraseña. Aceptar una invitación con un email que ya tiene
  cuenta, o registrar otra organización con él, pide la contraseña actual (con el bloqueo por intentos).
  Cambiar el email del perfil a uno que ya existe sigue prohibido, así que nadie puede enlazarse con una
  cuenta ajena.
- **No se puede invitar** a quien ya es miembro de la organización (aunque esté desactivado) ni al email de
  un administrador de la plataforma.
- **Login:** con varias cuentas utilizables, `POST /api/auth/login` responde
  `{ organizationRequired: true, organizations }` sin abrir sesión, y el cliente repite la petición con
  `organizationId`. Las cuentas desactivadas o de organizaciones desactivadas no se ofrecen.
- **Cambio de organización:** `GET /api/users/me/organizations` lista las cuentas enlazadas y
  `POST /api/auth/switch-organization` abre la de otra sin volver a escribir la contraseña y cierra la
  sesión anterior de ese dispositivo. Si la cuenta de destino tiene verificación en dos pasos, responde con
  su reto (se termina en `login/2fa`). El frontend recarga la app entera tras cambiar, para que no quede en
  memoria nada de la organización anterior.
