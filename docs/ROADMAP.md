# Roadmap SaaS de Zezame

> Documento vivo: estado **verificado en código y tests** de la transformación de Zezame en un SaaS
> multi-tenant. Sustituye a cualquier estado indicado en mensajes de commit o conversaciones.
> Última revisión: 2026-12-09 (Fase 9).

## Numeración

Los mensajes de commit históricos usan otra numeración ("Phase 2 = roles", "Phase 5 = invitaciones").
Este documento es la referencia. `docs/PLAN-MIGRACION-PLANTILLA.md` trata de otra cosa: la migración
de la interfaz de React a Angular, ya cerrada.

| Fase | Área | Estado | Evidencia |
|---|---|---|---|
| 0 | Preparación | ✅ Completada | Solución .NET + Angular compilan; proyecto `Zezame.Tests` con PostgreSQL desechable. Falta CI (Fase 11). |
| 1 | Arquitectura | ✅ Completada (con deuda menor) | Capas Domain/Infrastructure/Api, repositorios, `IUnitOfWork` para transacciones, excepciones de negocio → HTTP. |
| 2 | Organizaciones | ✅ Completada | `Organization` (Name, IsActive). Se crea al registrarse en una transacción junto a su Owner y su suscripción gratuita. |
| 3 | Multi-tenancy | ✅ Completada | Query filters fail-closed + tenant leído de BD por petición + validación de pertenencia en escrituras. Tests de aislamiento. |
| 4 | Autenticación | ✅ Completada | JWT de 15 min **validando caducidad**, refresh rotatorio con detección de reutilización, verificación de email, reset, cambio de contraseña. |
| 5 | Roles y permisos | ✅ Completada | Gestión de miembros (rol, desactivar/reactivar, transferir propiedad), `RolePolicy`, rol real leído de BD en cada petición. |
| 6 | Invitaciones | ✅ Completada | Ver §Fase 6. 25 casos de integración en `InvitationTests` (37 en total en el backend). |
| 7 | Suscripciones | ✅ Completada | Ver §Fase 7. 10 tests de integración. |
| 8 | Stripe | ✅ Completada | Ver §Fase 8. 11 tests de integración y 4 de mapeo (62 en total). Verificada de extremo a extremo con la cuenta de pruebas. |
| 9 | Administración de plataforma | ✅ Completada | Ver §Fase 9. 8 tests de integración (70 en total) y 4 de Angular. Verificada en el navegador. |
| 10 | Seguridad | 🟡 Parcial | Ver "Pendientes conocidos". |
| 11 | Production readiness | ⏳ Pendiente | |

## Fase 6: invitaciones (criterios de aceptación)

- Owner y Admin invitan por email con un rol **estrictamente inferior** al suyo (el Owner puede invitar Admins).
- El token tiene 256 bits aleatorios y solo se guarda su hash SHA-256. Caduca a los 7 días y es de uso único.
- Estados: `Pending`, `Accepted`, `Revoked` (persistidos) y `Expired` (derivado de la fecha).
- Reenviar genera un token nuevo, invalida el anterior y renueva la caducidad. Hay que esperar 60 s entre envíos.
- No puede haber dos invitaciones pendientes y vigentes para el mismo email en la misma organización.
- Límite de plazas: ver `docs/ARCHITECTURE.md` §Plazas. La concurrencia se controla con un bloqueo de fila por organización.
- La aceptación es transaccional y vuelve a comprobar el estado, la organización activa, el email libre y las plazas.
- Modelo de organización única (decisión D1): un email que ya tiene cuenta no puede ser invitado.
- Si el email no se puede enviar, la invitación se guarda igualmente y la API devuelve `emailSent: false`.
- Frontend: página **Equipo** (miembros, invitaciones con filtros por estado, plazas, invitar, reenviar,
  revocar, cambiar rol, desactivar, transferir propiedad) y pantalla de aceptación con vista previa.

## Fase 7: suscripciones (criterios de aceptación)

- Catálogo `Plan` en BD (migraciones `Subscriptions` y `StripeCatalog`). Precios en EUR sin IVA, solo mensuales
  (decisión 2026-12-09, alineada con los productos de Stripe):

  | Plan | Modelo | Plazas | Mensual |
  |---|---|---|---|
  | Gratis (`free`) | Fijo | 5 | 0 € |
  | Starter (`starter`) | Por plaza | 1–25 contratadas | 1,23 €/plaza |
  | Business (`business`) | Por plaza | Sin máximo | 2,45 €/plaza |

- Cada organización tiene **una** `Subscription` (plan, estado, periodo, plazas, fechas e ids externos para Stripe).
  Toda organización nueva nace en Gratis. La migración da de alta en Gratis a las organizaciones existentes.
- El límite de plazas sale del plan en vigor. Las suscripciones canceladas o con el pago incompleto aplican las condiciones de Gratis.
- Bajar de plan **no desactiva a nadie**. Mientras haya más usuarios activos que plazas, `overLimit = true` y no
  se puede invitar ni reactivar.
- API: `GET /api/billing/plans` (pública) y `GET /api/billing/subscription` (Admin u Owner). Los cambios de plan
  pasan por `SubscriptionService.ChangePlanAsync`, que usarán los webhooks de Stripe (Fase 8) y la administración
  de plataforma (Fase 9). **No hay endpoint de cambio de plan sin pago.**
- Frontend: página **Facturación** (Admin u Owner) con el plan actual, las plazas y el catálogo con precios mensuales y anuales.
  La página Equipo muestra el plan y un aviso de exceso de plazas.

## Fase 8: Stripe (criterios de aceptación)

- **Contratar:** el Owner elige plan y plazas en Facturación y se le redirige a **Stripe Checkout**. La tarjeta
  solo se introduce en Stripe; Zezame no recibe ni guarda datos de pago. Plazas: mínimo los usuarios activos,
  máximo el del plan.
- **Gestionar:** cambiar plazas o plan, la tarjeta y las facturas, o cancelar, en el **portal de cliente** de Stripe.
- **Sincronización:** la suscripción local solo cambia por webhook (`POST /api/billing/webhook`) con firma
  verificada. Cada evento relee la suscripción de Stripe, así que los eventos repetidos o desordenados son inocuos.
  Se ignoran los eventos tardíos de suscripciones antiguas.
- **Estados:** `active` y `trialing` aplican el plan; `past_due` lo mantiene (periodo de gracia); `unpaid`,
  `incomplete` y `paused` aplican Gratis; `canceled` vuelve a Gratis conservando el cliente.
- Los planes se identifican por **producto** de Stripe (`Stripe:Products:{código}`). El precio cobrado es el
  precio por defecto del producto.
- Solo el Owner contrata o abre el portal (403 para el resto). Con una suscripción de pago activa no se puede
  abrir otro checkout (409).

- **IVA:** Stripe Tax automático (`Stripe:AutomaticTax`). Precios sin IVA; Stripe lo añade según la dirección de
  facturación, que es obligatoria, y permite indicar el NIF.
- **Portal (cuenta de pruebas):** configuración `bpc_1UkkN4GV706UslOhj23X5kRX`, creada por API el 2026-12-09.
  Permite cancelar al final del periodo, cambiar entre Starter (1–25 plazas) y Business (sin máximo) con
  prorrateo, ver facturas y cambiar la tarjeta y los datos fiscales. En producción hay que crear una equivalente.

**Verificado de extremo a extremo con la cuenta de pruebas (2026-12-09), usando la Stripe CLI y una base desechable:**

1. Pago de Starter con 2 plazas y la tarjeta 4242: 2,46 € + 21 % de IVA. Los webhooks `created` y
   `checkout.session.completed` dejan el plan activo.
2. En el portal, cambio a Business con 3 plazas (con prorrateo): se sincroniza.
3. Cancelación en el portal: se ve como «Termina el …».
4. Fin de la suscripción: vuelve a Gratis y conserva el cliente.

La prueba destapó un fallo, ya corregido: con la API 2026-11 el portal programa la cancelación con `cancel_at`,
no con `cancel_at_period_end`.

Las descripciones de los productos de pruebas se alinearon con el catálogo el 2026-12-09 («De 1 a 25 usuarios» y
«Usuarios ilimitados»). En producción hay que usar los mismos textos.

## Fase 9: administración de plataforma (criterios de aceptación)

- **Quién:** usuarios con `IsPlatformAdmin`, sin organización. Se crean solo con el comando del Migrator
  `create-platform-admin` (contraseña por variable de entorno, mínimo 12 caracteres); no hay endpoint para
  crearlos ni para convertir a un usuario de una organización (decisión D1).
- **Autorización:** política `RequirePlatformAdmin` sobre un claim que pone `TenantResolutionMiddleware` leyendo la
  BD en cada petición; el claim del token se descarta. Retirar el permiso en BD corta el acceso al instante. Las
  escrituras vuelven a comprobar el permiso en BD.
- **API** (`/api/platform`): métricas (`stats`), listado de organizaciones con búsqueda por nombre o email del
  Owner, filtros por estado y plan y paginación (máximo 100), detalle, suspender, reactivar, asignar plan y
  auditoría.
- **Métricas:** organizaciones, usuarios, reparto por plan en vigor e ingresos mensuales **solo de lo cobrado en
  Stripe** (sin IVA). Las asignaciones manuales se cuentan aparte.
- **Detalle:** suscripción, plazas, miembros e indicadores de uso **agregados** (proyectos, registros de tiempo de
  los últimos 30 días, último registro). La plataforma no ve el contenido de las organizaciones.
- **Suspender/reactivar:** el motivo es obligatorio para suspender. Los usuarios pierden el acceso al instante
  (peticiones, login y refresh). No se borra nada y la suscripción de Stripe no se cancela.
- **Asignar plan:** sin cobro (cortesías, acuerdos o volver a Gratis), con motivo obligatorio y validación de
  plazas del catálogo. Se rechaza (409) si la organización paga con Stripe: el cambio se hace en Stripe y llega
  por webhook. Si después contratan con Stripe, el plan pagado sustituye al manual.
- **Auditoría:** tabla `platformauditlogs` (migración `PlatformAuditLog`, solo añade). Guarda actor, acción,
  organización, resumen del cambio y motivo, en la misma transacción que el cambio. Es de solo inserción.
- **Frontend:** panel `/platform` (Organizaciones, detalle y Auditoría). Un administrador de plataforma que
  entra en `/dashboard` va al panel, y los demás usuarios no pueden entrar en `/platform`. Los guards son solo
  de interfaz.
- **Fuera de alcance, a propósito:** suplantar a usuarios y borrar organizaciones. Ambas son irreversibles o
  delicadas y necesitan una decisión de negocio.

## Pendientes conocidos (priorizados)

| Prioridad | Tema | Fase |
|---|---|---|
| ALTA | `docker-compose.yml` tiene secretos en claro (contraseña de la BD, clave JWT). Pasarlos a `.env` y **rotarlos**, porque ya están en el historial de git. | 10/11 |
| MEDIA | Access y refresh tokens en `localStorage`: valorar mover el refresh token a una cookie httpOnly. | 10 |
| MEDIA | `environment.prod.ts` apunta a `localhost`. | 11 |
| MEDIA | `GetAllWithStatsAsync` carga en memoria todas las entradas de tiempo de cada proyecto. | 11 |
| BAJA | Hay binarios `.vs/` del Migrator versionados y un `obj/` en la raíz. | 11 |
| BAJA | Los specs de Angular son los generados por defecto. | 11 |
