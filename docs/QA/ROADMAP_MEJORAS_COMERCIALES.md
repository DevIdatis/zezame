# Roadmap de mejoras comerciales — Zezame

> Basado en la auditoría del 2026-12-09 (commit `332df42`, rama `main`). Cada afirmación remite a un caso `TEST-XXX` o a una incidencia `INC-XX` de `AUDITORIA_FUNCIONAL_Y_PLAN_DE_PRUEBAS.md`.

---

## 1. Estado actual del producto

| Área | Funcionalidad | Estado |
|---|---|---|
| Autenticación | Registro, login, refresh rotatorio en cookie HttpOnly, CSRF, bloqueo por fuerza bruta, verificación de email, cambio de contraseña | **Implementada** (TEST-001…012) |
| Autenticación | Recuperación de contraseña | **Implementada en API / con errores en UX y operación** (TEST-009, TEST-010) |
| Autenticación | 2FA | **Diseñada (botón) pero no implementada** |
| Organizaciones | Alta de organización y Owner | Implementada |
| Usuarios | Invitaciones, roles, jerarquía, plazas, desactivar/reactivar | Implementada (TEST-014…018) |
| Usuarios | Aceptar invitación en UI | **Parcial**: sin ojo ni requisitos (TEST-015) |
| Usuarios | Eliminar miembro / eliminar mi cuenta | No implementada (TEST-019) |
| Usuarios | Foto de perfil | Diseñada pero no implementada (TEST-022) |
| Usuarios | Cumpleaños | No implementada (TEST-048) |
| Multi-tenancy | Aislamiento de datos en API | **Implementada y verificada** (TEST-023, 26/26) |
| Multi-tenancy | Estado del navegador entre sesiones | **Con errores** (TEST-024) |
| Plataforma | Métricas, suspensión, auditoría | Implementada (TEST-025) |
| Proyectos | CRUD y miembros | Implementada; **con errores de visibilidad para Owner/Admin** (TEST-027) |
| Tareas | Crear y asignar | Implementada |
| Tareas | Editar, estado, borrar | No implementada (TEST-028) |
| Tareas | Elegir/crear desde «+» | **Parcial** (TEST-029) |
| Tiempo | Iniciar/pausar/reanudar/detener, persistencia | Implementada |
| Tiempo | Precisión, imputación tras reanudar | **Con errores** (TEST-032, TEST-033) |
| Tiempo | Entradas manuales | **Con errores**: sin validación de solapes/futuro/duración (TEST-037) |
| Tiempo | Corregir/borrar registros, auditoría, aprobación | No implementada (TEST-038) |
| Panel | Hoy | Implementada (sin la sesión en curso) |
| Panel | Semana, mes, productividad, actividad reciente, racha, meta | **Diseñada pero no implementada** (datos fijos/ficticios, TEST-036) |
| Informes | Resumen, calendario, semanas, proyectos (mes, usuario actual) | Implementada **con errores de cálculo** (TEST-040, TEST-041) |
| Informes | Por usuario, rango libre, periodos rápidos | No implementada (TEST-042, TEST-043) |
| Exportación | CSV resumen | Implementada (TEST-044) |
| Exportación | Excel HH:mm, PDF | No implementada (TEST-045) |
| Tiempo real | Temporizador sincronizado (SignalR) | Implementada (no verificada en multi-pestaña) |
| Tiempo real | Usuarios conectados | No implementada (TEST-047) |
| Facturación | Planes, plazas, Stripe checkout/portal/webhooks | Implementada; **pagos no verificables** en la auditoría |
| Facturación | Ajustes › Facturación | **Con errores graves**: datos ficticios (TEST-050) |
| Landing | Página pública | **Con errores**: contenido ficticio, sin legales (TEST-052) |
| Legal | Privacidad, términos, cookies, DPA, registro de jornada | No implementada |
| Calidad | Tests unitarios/integración | 78 backend + 30 frontend, todos en verde; sin E2E |

---

## 2. Evaluación comercial

| Dimensión | Nota (0–10) | Comentario |
|---|---|---|
| Seguridad y multi-tenancy | 8 | Lo mejor del producto. Falta 2FA, borrado de cuenta y limpiar estado del navegador. |
| Onboarding | 4 | Registro rápido, pero modal recortado, requisitos de contraseña ocultos, recuperación confusa y tildes rotas en la primera pantalla. |
| Organizaciones y usuarios | 6 | Roles y plazas bien resueltos. Falta baja de usuarios, foto, y que dirección vea los proyectos. |
| Registro de tiempo | 4 | El flujo funciona, pero el dato no es fiable (truncado, pausas, imputación, solapes) y no se puede corregir. |
| Informes | 3 | Solo mes y usuario actual; cifra principal incorrecta; sin informes de equipo detallados ni Excel/PDF. Es lo que paga un responsable. |
| UX/UI | 5 | Estética cuidada, pero widgets falsos, controles nativos, textos en inglés y accesibilidad pobre. |
| Confianza / legal | 2 | Datos ficticios visibles a clientes y sin páginas legales. |

**Conclusión:** la base técnica es buena para vender, pero el producto todavía no cumple la promesa principal («saber cuánto trabaja mi equipo, con datos fiables y exportables») y muestra información inventada.

---

## 3. Feedback recibido (resumen)

| ID | Feedback |
|---|---|
| FB-01 | Exportar informes en PDF |
| FB-02 | Cumpleaños del equipo |
| FB-03 | La recuperación de contraseña no funciona |
| FB-04 | «Timer» aparece en inglés |
| FB-05 | El estilo de desplegables y calendarios no encaja |
| FB-06 | Poder crear/elegir tareas desde el botón «+» |
| FB-07 | Icono de ojo para ver la contraseña al aceptar la invitación |
| FB-08 | Los requisitos de la contraseña no están claros |
| FB-09 | Las tildes se ven mal |
| FB-10 | Informes por usuario y por rango de fechas para administradores |
| FB-11 | Periodos rápidos en informes |
| FB-12 | Exportar a Excel en formato HH:mm |
| FB-13 | Foto de perfil |
| FB-14 | Corregir o restar tiempo, con auditoría y aprobación |
| FB-15 | Ver usuarios conectados en tiempo real |
| FB-16 | Objetivo configurable (no 40 h fijas) |
| FB-17 | Actividad reciente |
| FB-18 | Diferenciar Stop y Pausa; la pausa no debe contar en la productividad |

---

## 4. Análisis de los 18 puntos

### FB-01 — PDF
- **Funcionalidad:** exportación de informes.
- **Estado:** No implementada. **¿Se reproduce?** Sí (TEST-045: `/reports/export?format=pdf` → 404; la UI solo ofrece CSV).
- **Problema:** los responsables necesitan un documento firmable/archivable (registro de jornada).
- **Solución:** endpoint `GET /reports/export?format=pdf&userId&from&to` generado en servidor (QuestPDF u otra librería .NET), con cabecera de organización, periodo, detalle diario en HH:mm, totales y espacio de firma.
- **Prioridad:** P1 · **Complejidad:** M · **Dependencias:** FB-10, FB-11, corrección de cálculos (P0-04/05).
- **Criterios de aceptación:** un Admin descarga el PDF de cualquier usuario y rango; los totales coinciden al minuto con la pantalla; tildes correctas; el Employee solo puede descargar el suyo.

### FB-02 — Cumpleaños
- **Funcionalidad:** fecha de nacimiento opcional y aviso.
- **Estado:** No implementada. **¿Se reproduce?** Sí (TEST-048).
- **Problema:** demanda de «cultura de equipo»; aporta poco valor comercial y trata un dato personal.
- **Solución:** campo opcional día/mes (sin año), consentimiento explícito, visible solo en la organización; widget «Cumpleaños esta semana» y notificación el día.
- **Prioridad:** P4 · **Complejidad:** S · **Dependencias:** migración de `User`, notificaciones.
- **Criterios:** el usuario puede no rellenarlo o borrarlo; solo miembros de su organización lo ven; no se exporta.

### FB-03 — Recuperación de contraseña rota
- **Funcionalidad:** forgot/reset.
- **Estado:** Implementada en API, con errores en UX y operación. **¿Se reproduce?** En local la API funciona (TEST-009); la UX sí se reproduce (TEST-010). En producción no verificable.
- **Problema:** (a) el envío por Resend se ignora si falla; (b) `FRONTEND_URL` mal configurada genera enlaces a localhost; (c) la UI exige escribir el email antes y silencia errores, incluido el 429; (d) reset sin ojo ni requisitos.
- **Solución:** log de error y alerta cuando falla el envío; verificar dominio en Resend y `FRONTEND_URL`; página `/forgot-password` con mensaje de confirmación siempre visible; componente de contraseña común.
- **Prioridad:** **P0** · **Complejidad:** S · **Dependencias:** acceso al entorno de producción.
- **Criterios:** en producción, el email llega en < 1 min a Gmail y Outlook; el enlace abre el dominio público; los errores se muestran; prueba E2E automatizada.

### FB-04 — «Timer» en inglés
- **Estado:** Con errores. **¿Se reproduce?** Sí (TEST-053): «Timer», «Pro Timer», «Tiempo focus».
- **Solución:** «Temporizador», «Concentración»; extraer textos a un fichero de traducciones (base para i18n).
- **Prioridad:** P2 · **Complejidad:** XS · **Dependencias:** ninguna.
- **Criterios:** ningún texto de la UI en inglés (revisión con búsqueda en plantillas).

### FB-05 — CSS de desplegables y calendarios
- **Estado:** Con errores. **¿Se reproduce?** Sí (TEST-039): controles nativos.
- **Solución:** componentes propios `app-select`, `app-date-picker`, `app-time-input` (o una librería ligera compatible con Tailwind), accesibles con teclado.
- **Prioridad:** P2 · **Complejidad:** M · **Dependencias:** ninguna.
- **Criterios:** mismo aspecto en Chrome, Firefox, Safari y móvil; navegación por teclado; pasan los tests de accesibilidad.

### FB-06 — Tareas desde el «+»
- **Estado:** Parcial. **¿Se reproduce?** Sí (TEST-029).
- **Solución:** el diálogo muestra «Mis tareas asignadas» (`/activities/my`) agrupadas por proyecto y buscador; «Crear tarea» llama a `POST /activities` si el rol lo permite (o crea una tarea personal si se decide permitirlo).
- **Prioridad:** P1 · **Complejidad:** S · **Dependencias:** decisión de producto sobre quién crea tareas; CRUD de tareas (P1).
- **Criterios:** el empleado ve sus tareas sin elegir antes el proyecto; la tarea creada aparece en el proyecto y en informes.

### FB-07 — Ojo en la invitación
- **Estado:** Parcial. **¿Se reproduce?** Sí (TEST-015).
- **Solución:** reutilizar el campo de contraseña con ojo del login en invitación y reset; añadir confirmación.
- **Prioridad:** P1 · **Complejidad:** XS.
- **Criterios:** ojo y confirmación en registro, invitación y reset; `aria-label` «Mostrar contraseña».

### FB-08 — Requisitos de contraseña
- **Estado:** Con errores. **¿Se reproduce?** Sí (TEST-003, TEST-010, TEST-015).
- **Solución:** checklist en vivo (8 caracteres, mayúscula, minúscula, número) idéntica a `AuthValidators.cs`; idealmente servida por la API para no duplicar.
- **Prioridad:** P1 · **Complejidad:** XS.
- **Criterios:** los requisitos se ven antes de escribir y se marcan al cumplirse en los tres formularios.

### FB-09 — Tildes
- **Estado:** Con errores. **¿Se reproduce?** Sí (TEST-021).
- **Causa raíz:** `atob` en `auth.service.ts` interpreta el payload UTF-8 como Latin-1.
- **Solución:** decodificar con `TextDecoder` o usar `/users/me`.
- **Prioridad:** **P0** (primera pantalla tras el login, nombre del cliente) · **Complejidad:** XS.
- **Criterios:** test unitario con «José Núñez Güell / Fundación Ñandú»; cabecera, saludo y tarjeta correctos.

### FB-10 — Informes por usuario y rango (administradores)
- **Estado:** No implementada. **¿Se reproduce?** Sí (TEST-042).
- **Solución:** `GET /reports/{summary|daily|entries}?userId=&from=&to=` con autorización: Owner/Admin cualquier usuario de la organización; Manager sus equipos; Employee solo él. Pantalla «Informes de equipo» con selector de persona y rango, tabla diaria y detalle de entradas.
- **Prioridad:** **P0** (es lo que compra el responsable) · **Complejidad:** L · **Dependencias:** corrección de cálculos, zona horaria.
- **Criterios:** un Admin ve el informe de cualquier miembro; un Manager no ve a personas fuera de sus proyectos (403); B no ve A (404); totales iguales al export.

### FB-11 — Periodos rápidos
- **Estado:** No implementada. **¿Se reproduce?** Sí (TEST-043).
- **Solución:** selector «Hoy, Esta semana, Semana pasada, Este mes, Mes pasado, Trimestre, Año, Personalizado», sobre el modelo `from/to`.
- **Prioridad:** P1 · **Complejidad:** S · **Dependencias:** FB-10 (API por rango).
- **Criterios:** semanas de lunes a domingo en la zona horaria de la organización.

### FB-12 — Excel en HH:mm
- **Estado:** No implementada (TEST-045); el CSV actual usa decimales y coma (TEST-044).
- **Solución:** `.xlsx` en servidor (ClosedXML) con hoja de resumen y hoja de detalle; duraciones como tiempo de Excel con formato `[h]:mm`; escapar celdas que empiecen por `= + - @`.
- **Prioridad:** P1 · **Complejidad:** M · **Dependencias:** FB-10, FB-11.
- **Criterios:** al abrirlo en Excel en español las horas suman correctamente y se ven como 11:15.

### FB-13 — Foto de perfil
- **Estado:** Diseñada pero no implementada (TEST-022).
- **Solución:** subida a almacenamiento de objetos (S3/R2/Azure Blob) con URL firmada, límite de tamaño y tipo, recorte cuadrado; fallback a iniciales.
- **Prioridad:** P3 · **Complejidad:** M · **Dependencias:** almacenamiento externo, migración de `User`.
- **Criterios:** máximo 2 MB, JPG/PNG/WebP; se ve en cabecera, Equipo e informes; se borra con la cuenta.

### FB-14 — Corregir o restar tiempo con auditoría y aprobación
- **Estado:** No implementada (TEST-038). Además hay entradas imposibles (TEST-037).
- **Solución:** (1) edición/borrado de entradas propias dentro de un plazo configurable; (2) tabla `time_entry_audit` con antes/después, autor, motivo y fecha; (3) opcional por organización: las correcciones quedan «pendientes» hasta que un Manager/Admin las aprueba; (4) validación de solapes, futuro y duración máxima.
- **Prioridad:** **P0** (edición + auditoría + validación) / P2 (flujo de aprobación) · **Complejidad:** L · **Dependencias:** migraciones, notificaciones, roles.
- **Criterios:** ninguna modificación sin rastro; motivo obligatorio; el informe refleja el valor aprobado; un Employee no puede aprobar lo suyo.

### FB-15 — Usuarios conectados en tiempo real
- **Estado:** No implementada (TEST-047).
- **Solución:** estado derivado del temporizador activo («Trabajando en X desde 09:12», «En pausa», «Sin actividad») difundido por SignalR a Owner/Admin/Manager. Mejor que «conectado», que no aporta información de trabajo.
- **Prioridad:** P2 · **Complejidad:** M · **Dependencias:** grupos de SignalR por organización, permisos.
- **Criterios:** el cambio se refleja en < 5 s; un Employee no ve a los demás salvo que la organización lo active; B nunca recibe eventos de A.

### FB-16 — Objetivo configurable
- **Estado:** Con errores: 6 h diarias y 40 h semanales fijas (TEST-036, TEST-040).
- **Solución:** jornada por organización con excepción por usuario (horas por día de la semana); usar en meta diaria, semanas e informes (horas extra / déficit).
- **Prioridad:** P1 · **Complejidad:** M · **Dependencias:** migración (organización y usuario).
- **Criterios:** un usuario a media jornada ve 20 h; el informe muestra diferencia con el objetivo.

### FB-17 — Actividad reciente
- **Estado:** Diseñada pero no implementada: lista fija en el código (TEST-036).
- **Solución:** últimas N entradas reales del usuario (y del equipo para responsables) con acción «continuar».
- **Prioridad:** **P0** retirar los datos falsos; P2 implementar la versión real · **Complejidad:** S.
- **Criterios:** sin datos ficticios en ninguna pantalla; «continuar» inicia el temporizador con el mismo proyecto y tarea.

### FB-18 — Stop frente a Pausa
- **Estado:** Con errores (TEST-035, TEST-040).
- **Problema:** la pausa suma en «Horas totales» y reduce la «productividad»; tras reanudar se pierde el proyecto (TEST-032); la UI no explica la diferencia.
- **Solución:** definir: *Pausa* = descanso dentro de la jornada, no computa como trabajo; *Stop* = fin del tramo/jornada. Mostrar «Trabajo» y «Pausas» por separado; eliminar la productividad basada en pausas (o basarla en objetivo); conservar proyecto/tarea al reanudar.
- **Prioridad:** **P0** · **Complejidad:** S.
- **Criterios:** en el escenario de la sección 6 del informe de auditoría, «Horas trabajadas» = 11:15 y «Pausas» = 0:45.

---

## 5. Mejoras adicionales detectadas

| ID | Mejora | Origen |
|---|---|---|
| MA-01 | Eliminar datos ficticios: Ajustes › Facturación, landing, racha, nivel, actividad reciente | TEST-036, TEST-050, TEST-052 |
| MA-02 | Limpiar cachés y estado al cerrar sesión | TEST-024 |
| MA-03 | Owner/Admin ven todos los proyectos | TEST-027 |
| MA-04 | Duraciones con precisión de segundos y presentación HH:mm en toda la app | TEST-033, TEST-040 |
| MA-05 | Zona horaria IANA por organización/usuario; agrupación en hora local | TEST-041 |
| MA-06 | Páginas legales (privacidad, términos, cookies), banner de cookies, DPA para clientes | TEST-052 |
| MA-07 | Baja de usuarios y de cuenta con anonimización; exportación de datos personales | TEST-019 |
| MA-08 | CRUD y estados de tareas; progreso real de proyectos | TEST-028 |
| MA-09 | Ocultar controles sin función (2FA, foto, eliminar cuenta, idioma) hasta implementarlos | TEST-051 |
| MA-10 | 2FA (TOTP) para Owner/Admin | TEST-051 |
| MA-11 | Modal de login sin recortes; accesibilidad (`aria-label`) | TEST-013, TEST-055 |
| MA-12 | Revisar `environment.prod.ts` y la configuración de producción (FRONTEND_URL, Resend, Swagger) | INC-21 |
| MA-13 | Pruebas E2E (Playwright) de onboarding, temporizador e informes, e incluir `api_audit.py` y el escenario de cálculo en CI | TEST-057 |
| MA-14 | Recordatorio de temporizador olvidado («llevas 10 h en marcha») | TEST-037/038 |
| MA-15 | Multi-organización por email (consultores) | TEST-020 |
| MA-16 | Invalidez inmediata del access token tras logout (versión de sesión) | TEST-007 |
| MA-17 | Monitorización: errores (Sentry o similar), alertas de email fallido, copias de seguridad verificadas | Sección 8 |
| MA-18 | Notificaciones por email configurables reales (no `localStorage`) | TEST-051 |

---

## 6. Backlog

Complejidad: XS (< 0,5 día) · S (1–2 días) · M (3–5 días) · L (1–2 semanas) · XL (> 2 semanas).

| ID | Funcionalidad | Origen | Problema | Estado | Prioridad | Complejidad | Backend | Frontend | BD | Seguridad | Dependencias | Valor comercial |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| BL-01 | Quitar facturación ficticia de Ajustes | MA-01 / INC-01 | Muestra plan y tarjeta inventados | Con errores | P0 | XS | No | Sí | No | No | — | Muy alto (confianza) |
| BL-02 | Quitar datos ficticios del panel (actividad, racha, nivel) | FB-17 / MA-01 | Información inventada | Con errores | P0 | XS | No | Sí | No | No | — | Alto |
| BL-03 | Landing veraz + páginas legales + cookies | MA-06 / INC-09 | Cifras/testimonios inventados, sin legales | Con errores | P0 | M | No | Sí | No | Sí (RGPD) | Textos legales | Muy alto |
| BL-04 | Limpiar estado al cerrar sesión | MA-02 / INC-02 | Fuga de datos entre usuarios | Con errores | P0 | S | No | Sí | No | Sí | — | Alto |
| BL-05 | Corregir tildes (decodificación JWT) | FB-09 / INC-11 | «JosÃ©» | Con errores | P0 | XS | No | Sí | No | No | — | Alto |
| BL-06 | Recuperación de contraseña fiable | FB-03 / INC-10 | Fallos silenciados, UX confusa | Con errores | P0 | S | Sí | Sí | No | Sí | Acceso a producción | Muy alto |
| BL-07 | Pausa fuera de «horas trabajadas» y productividad | FB-18 / INC-06 | Totales inflados | Con errores | P0 | S | Sí | Sí | No | No | — | Muy alto |
| BL-08 | Precisión de duraciones (segundos) y HH:mm | MA-04 / INC-05 | Se pierde tiempo | Con errores | P0 | M | Sí | Sí | Sí (dato/migración de cálculo) | No | — | Muy alto |
| BL-09 | Conservar proyecto/tarea al reanudar | FB-18 / INC-07 | Imputación perdida | Con errores | P0 | XS | Sí | No | No | No | — | Alto |
| BL-10 | Owner/Admin ven todos los proyectos | MA-03 / INC-03 | Dirección no ve nada | Con errores | P0 | S | Sí | No | No | Sí (autorización) | — | Muy alto |
| BL-11 | Editar/borrar registros con auditoría + validación de solapes/futuro/duración | FB-14 / INC-04, INC-12 | Datos incorregibles e imposibles | No implementada | P0 | L | Sí | Sí | Sí | Sí | — | Muy alto |
| BL-12 | Informes por usuario y rango para Admin/Manager | FB-10 | Sin informes de equipo | No implementada | P0 | L | Sí | Sí | No | Sí | BL-07, BL-08, BL-13 | Muy alto |
| BL-13 | Zona horaria y agrupación en hora local | MA-05 / INC-13 | Día equivocado | Con errores | P1 | M | Sí | Sí | Sí | No | — | Alto |
| BL-14 | Periodos rápidos | FB-11 | Solo por mes | No implementada | P1 | S | Sí | Sí | No | No | BL-12 | Alto |
| BL-15 | Exportación Excel HH:mm | FB-12 | Solo CSV decimal | No implementada | P1 | M | Sí | Sí | No | Sí (inyección de fórmulas) | BL-12 | Muy alto |
| BL-16 | Exportación PDF | FB-01 | No existe | No implementada | P1 | M | Sí | Sí | No | No | BL-12 | Alto |
| BL-17 | Objetivos configurables | FB-16 / INC-18 | 6 h / 40 h fijas | Con errores | P1 | M | Sí | Sí | Sí | No | — | Alto |
| BL-18 | Componente de contraseña: ojo, confirmación, requisitos en vivo | FB-07, FB-08 | Usuarios bloqueados al crear contraseña | Parcial | P1 | S | No | Sí | No | No | — | Medio |
| BL-19 | «+» con mis tareas y creación real | FB-06 / INC-15 | Texto libre | Parcial | P1 | S | Sí | Sí | No | Sí | BL-20 | Alto |
| BL-20 | CRUD y estados de tareas | MA-08 / INC-14 | No se completan tareas | No implementada | P1 | M | Sí | Sí | Sí | Sí | — | Alto |
| BL-21 | Modal de login y accesibilidad | MA-11 / INC-16, INC-19 | Recortado, sin nombres | Con errores | P1 | S | No | Sí | No | No | — | Medio |
| BL-22 | Configuración de producción y monitorización | MA-12, MA-17 / INC-21 | Riesgos de despliegue | No verificado | P1 | M | Sí | Sí | No | Sí | Acceso a producción | Alto |
| BL-23 | Baja de usuario y de cuenta (RGPD) | MA-07 / INC-20 | No existe | No implementada | P1 | M | Sí | Sí | Sí | Sí | BL-03 | Alto (legal) |
| BL-24 | Ocultar controles sin función | MA-09 / INC-17 | Botones muertos | Con errores | P1 | XS | No | Sí | No | No | — | Medio |
| BL-25 | Pruebas E2E y escenario de cálculo en CI | MA-13 | Regresiones no detectadas | No implementada | P1 | M | Sí | Sí | No | No | — | Medio |
| BL-26 | Textos en español | FB-04 / INC-23 | «Timer» | Con errores | P2 | XS | No | Sí | No | No | — | Medio |
| BL-27 | Componentes de select/fecha/hora | FB-05 / INC-22 | Controles nativos | Con errores | P2 | M | No | Sí | No | No | — | Medio |
| BL-28 | Panel con semana, mes y actividad reciente reales | FB-17 / INC-08 | Ceros y lista fija | Diseñada | P2 | S | No | Sí | No | No | BL-07, BL-08 | Medio |
| BL-29 | Estado del equipo en tiempo real | FB-15 | No existe | No implementada | P2 | M | Sí | Sí | No | Sí | — | Alto |
| BL-30 | Flujo de aprobación de correcciones | FB-14 | No existe | No implementada | P2 | M | Sí | Sí | Sí | Sí | BL-11 | Alto |
| BL-31 | Recordatorio de temporizador olvidado | MA-14 | Horas falsas por olvido | No implementada | P2 | S | Sí | Sí | No | No | — | Medio |
| BL-32 | 2FA TOTP | MA-10 | Botón sin función | Diseñada | P2 | M | Sí | Sí | Sí | Sí | — | Medio (empresas) |
| BL-33 | Responsive del dashboard móvil | INC-24 | Desborde 13 px | Con errores | P3 | XS | No | Sí | No | No | — | Bajo |
| BL-34 | Foto de perfil | FB-13 | No existe | Diseñada | P3 | M | Sí | Sí | Sí | Sí (subida de ficheros) | Almacenamiento | Bajo |
| BL-35 | Notificaciones configurables reales | MA-18 | Solo `localStorage` | Parcial | P3 | S | Sí | Sí | Sí | No | — | Bajo |
| BL-36 | Revocación inmediata del access token | MA-16 / INC-25 | 15 min de validez | Con errores | P3 | S | Sí | No | Sí | Sí | — | Bajo |
| BL-37 | Multi-organización por email | MA-15 | Un email, una organización | Decisión de diseño | P4 | XL | Sí | Sí | Sí | Sí | — | Medio |
| BL-38 | Cumpleaños | FB-02 | No existe | No implementada | P4 | S | Sí | Sí | Sí | Sí (dato personal) | — | Bajo |
| BL-39 | App móvil / PWA | Landing | Anunciada y no existe | No implementada | P4 | XL | No | Sí | No | No | — | Medio |

---

## 7. Prioridades P0–P4

- **P0 — Bloquea la venta (hacer antes de cobrar a nadie):** BL-01 a BL-12.
  Eliminar todo dato ficticio, páginas legales, fuga de estado, tildes, recuperación de contraseña, cálculos correctos (pausas, segundos, reanudar), visibilidad de Owner/Admin, corrección auditada de registros con validación, e informes por usuario y rango.
- **P1 — Necesario para una venta sostenible (primeros clientes de pago):** BL-13 a BL-25.
  Zona horaria, periodos rápidos, Excel/PDF, objetivos, formularios de contraseña, tareas, login/accesibilidad, producción y monitorización, RGPD (bajas), ocultar botones muertos, E2E.
- **P2 — Diferenciación y feedback importante:** BL-26 a BL-32.
- **P3 — Pulido:** BL-33 a BL-36.
- **P4 — Puede esperar / validar demanda:** BL-37 a BL-39.

---

## 8. Dependencias

```
BL-07 (pausas) ─┐
BL-08 (segundos)├─► BL-12 (informes por usuario y rango) ─► BL-14 (periodos) ─► BL-15 (Excel) / BL-16 (PDF)
BL-13 (zona h.) ┘                                         └─► BL-28 (panel real)
BL-11 (edición + auditoría) ─► BL-30 (aprobación)
BL-20 (CRUD tareas) ─► BL-19 (tareas en «+»)
BL-03 (legales) ─► BL-23 (bajas RGPD)
BL-22 (config. producción) ─► verificación real de BL-06 (emails)
BL-17 (objetivos) ─► informes de horas extra/déficit en BL-12
```

---

## 9. Complejidad estimada (orientativa, 1 desarrollador full-stack)

| Bloque | Elementos | Estimación |
|---|---|---|
| P0 | BL-01…BL-12 | 5–7 semanas |
| P1 | BL-13…BL-25 | 6–8 semanas |
| P2 | BL-26…BL-32 | 4–5 semanas |
| P3 | BL-33…BL-36 | 1–2 semanas |
| P4 | BL-37…BL-39 | A valorar según demanda |

Las estimaciones son de orden de magnitud a partir de la revisión del código; no incluyen QA manual ni redacción legal.

---

## 10. Qué falta para poder vender

1. Que **nada de lo que ve un cliente sea inventado** (facturación en Ajustes, landing, panel).
2. **Datos horarios correctos y corregibles con rastro**: sin truncados, pausas separadas, imputación conservada, validación de entradas y auditoría de cambios. En España el registro de jornada debe ser fiable y conservarse 4 años; este es el argumento de venta principal.
3. **Informes para el responsable**: por persona, por rango y exportables (Excel HH:mm y PDF).
4. **Owner/Admin ven toda su organización.**
5. **Onboarding sin fricción**: tildes, contraseñas, recuperación verificada en producción.
6. **Marco legal**: privacidad, términos, cookies, DPA, baja de usuarios.
7. **Pagos verificados** con Stripe en modo test y en producción, y operación (monitorización y copias de seguridad).

## 11. Qué puede esperar

Cumpleaños, foto de perfil, multi-organización, app móvil, 2FA (salvo para clientes que lo exijan), estado en tiempo real del equipo, flujo de aprobación (puede bastar con auditoría al principio), responsive fino, revocación inmediata del access token.

## 12. Recomendación final

No lanzar la comercialización todavía. La base técnica (seguridad, roles, multi-tenancy, facturación por plazas) es buena y justifica seguir. Recomendación:

1. **Sprint de confianza (1 semana):** BL-01, BL-02, BL-04, BL-05, BL-09, BL-10, BL-24 y el arreglo de la landing. Son cambios pequeños con gran impacto.
2. **Sprint de dato fiable (2–3 semanas):** BL-06, BL-07, BL-08, BL-11, BL-13.
3. **Sprint de informes (2–3 semanas):** BL-12, BL-14, BL-15, BL-16, BL-17.
4. Legal (BL-03, BL-23) en paralelo con asesoría.
5. Beta cerrada con 3–5 organizaciones reales y precio de lanzamiento; repetir esta auditoría (el script `docs/QA/scripts/api_audit.py` y el escenario de cálculo son reutilizables) antes de abrir la venta.
