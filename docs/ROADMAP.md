# Roadmap SaaS de Zezame

> Documento vivo: estado **verificado en código y tests** de la transformación de Zezame en un SaaS
> multi-tenant. Sustituye a cualquier estado indicado en mensajes de commit o conversaciones.
> Última revisión: 2026-12-09 (Fase 7).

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
| 7 | Suscripciones | ✅ Completada | Ver §Fase 7. 10 tests de integración (47 en total). |
| 8 | Stripe | ⏳ Pendiente | Requiere cuenta y claves de prueba de Stripe. |
| 9 | Administración de plataforma | ⏳ Pendiente | `User.IsPlatformAdmin` existe; no hay endpoints. |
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

- Catálogo `Plan` en BD (sembrado en la migración `Subscriptions`). Precios provisionales en EUR, sin impuestos:

  | Plan | Modelo | Plazas | Mensual | Anual |
  |---|---|---|---|---|
  | Gratis (`free`) | Fijo | 5 | 0 € | 0 € |
  | Pro (`pro`) | Por plaza | 1–100 contratadas | 6 €/plaza | 60 €/plaza |
  | Business (`business`) | Fijo | Ilimitadas | 149 € | 1.490 € |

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

## Pendientes conocidos (priorizados)

| Prioridad | Tema | Fase |
|---|---|---|
| ALTA | `docker-compose.yml` tiene secretos en claro (contraseña de la BD, clave JWT). Pasarlos a `.env` y **rotarlos**, porque ya están en el historial de git. | 10/11 |
| MEDIA | Access y refresh tokens en `localStorage`: valorar mover el refresh token a una cookie httpOnly. | 10 |
| MEDIA | `environment.prod.ts` apunta a `localhost`. | 11 |
| MEDIA | `GetAllWithStatsAsync` carga en memoria todas las entradas de tiempo de cada proyecto. | 11 |
| BAJA | Hay binarios `.vs/` del Migrator versionados y un `obj/` en la raíz. | 11 |
| BAJA | Los specs de Angular son los generados por defecto. | 11 |
