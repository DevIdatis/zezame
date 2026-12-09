# Auditoría funcional y plan de pruebas — Zezame

> Documento generado en la auditoría final de producto (punto 11 del roadmap).
> Durante la auditoría **no se modificó código, configuración ni base de datos del proyecto**. Solo se crearon esta documentación, un script de pruebas (`docs/QA/scripts/api_audit.py`) y las evidencias de `docs/QA/evidencias/`.

---

## 1. Información general

| Campo | Valor |
|---|---|
| Fecha de ejecución | 2026-12-09 |
| Versión auditada | commit `332df42` («feat(security): sesión en cookie HttpOnly, bloqueo por fuerza bruta y endurecimiento de la API») |
| Rama | `main` (sin cambios locales en código; solo `docs/QA/` sin seguimiento) |
| Entorno | Local, Windows 11. API en `Development`, frontend con `ng serve` |
| URL frontend | `http://localhost:4200` |
| URL API | `https://localhost:7107/api` (perfil `https` de `launchSettings.json`) |
| Base de datos | PostgreSQL 18 **aislada para la auditoría**: contenedor Docker `zezame-audit-db` en `127.0.0.1:5433`, BD `zezame_audit`, migraciones aplicadas con `Zezame.Migrator`. La BD de desarrollo habitual (`zezame-db`, puerto 5432) **no se tocó**. |
| Email | `Email__Provider=Log` (los correos se escriben en el log de la API; no se envió ningún email real) |
| Stripe | Desactivado (claves vacías). Los pagos no se pudieron probar. |
| Herramientas | `dotnet test` (xUnit + Testcontainers), `ng test` (Karma/ChromeHeadless), script Python 3.12 solo con biblioteca estándar (`docs/QA/scripts/api_audit.py`), navegador integrado de Claude Desktop (capturas, lectura del DOM, emulación de móvil 375×812 y tablet 768×1024), `psql` para el escenario de cálculo |

### Cómo reproducir

1. Levantar un PostgreSQL vacío y aplicar migraciones con `Zezame.Migrator`.
2. Arrancar la API con `ConnectionStrings__Default` apuntando a esa BD, `Email__Provider=Log` y las claves de Stripe vacías.
3. Ejecutar:
   ```powershell
   $env:QA_API="https://localhost:7107/api"; $env:QA_PASSWORD="<contraseña de prueba>"; $env:QA_API_LOG="<ruta al log de la API>"; python docs/QA/scripts/api_audit.py
   ```
   El script crea las organizaciones y usuarios de prueba, lee los enlaces de invitación/verificación/reset del log de la API y registra cada caso como PASS/FAIL.
4. Para el escenario de cálculo, ejecutar `docs/QA/evidencias/calculo-escenario-noviembre-2026.sql` **solo en la BD aislada** y consultar los endpoints de informes de noviembre de 2026.

---

## 2. Cuentas de prueba

Todas las cuentas usan el dominio reservado `zezame.test` y comparten una contraseña de prueba generada para la auditoría que **no se incluye en este documento**.

| Cuenta | Nombre | Rol | Organización |
|---|---|---|---|
| owner.a@zezame.test | José Núñez Güell | Owner | Fundación Ñandú QA (plan Gratis, 5/5 plazas) |
| admin.a@zezame.test | Ana Administradora | Admin | Fundación Ñandú QA |
| manager.a@zezame.test | Íñigo Ramírez | Manager | Fundación Ñandú QA |
| employee.a@zezame.test | Lucía Peñalver | Employee | Fundación Ñandú QA |
| employee2.a@zezame.test | François Çelik Müller | Employee | Fundación Ñandú QA |
| owner.b@zezame.test | Bruno Beta | Owner | Organización Beta QA |
| employee.b@zezame.test | Berta Beta | Employee | Organización Beta QA |
| nuevo.b@zezame.test | Núria Ibáñez | Employee (invitada y aceptada desde la UI) | Organización Beta QA |
| nospecial@zezame.test | — | Owner | Org Sin Especiales QA (contraseña sin carácter especial) |
| platform.qa@zezame.test | — | Administrador de plataforma | — (creado con el comando del Migrator) |

Los nombres con tildes, eñes, cedillas y diéresis se eligieron a propósito para probar la codificación (feedback 9).

---

## 3. Datos de prueba

| Dato | Detalle |
|---|---|
| Proyecto A | «Campaña de Navidad — Ñandú (editado)», creado por el Manager; miembro: Lucía; descripción con tildes |
| Tarea A | «Diseñar cartelería», asignada a Lucía |
| Proyecto XSS | Nombre `<img src=x onerror=alert('xss')>`, descripción `<script>alert(1)</script>` (org A, creado por el Manager) |
| Proyecto B | «Proyecto B» (org B) |
| Entradas manuales | 2026-12-01 09:00–10:30 y 10:00–11:00 (solapadas), una en junio de 2027 y una de 456 h (Lucía) |
| Sesiones de temporizador | Lucía: ~65 s trabajo + ~65 s pausa + ~40 s trabajo (API); 15 s + 6 s + 5 s (UI) |
| Escenario de cálculo | employee2.a, noviembre de 2026 (UTC), insertado por SQL en la BD aislada — ver sección 6 |

---

## 4. Casos de prueba

Leyenda de evidencias: `API-…` son identificadores del fichero `evidencias/api_audit_resultados.txt`; los ficheros `NN-….jpg/png` son capturas de `evidencias/`.

### 4.1 Autenticación y registro

**ID:** TEST-001
**Nombre:** Registro de organización con nombre acentuado
**Objetivo:** Comprobar el alta de una organización y su Owner, y que los caracteres especiales se conservan.
**Precondiciones:** BD vacía. API en marcha.
**Perfil:** Anónimo
**Pasos:** 1) `POST /api/auth/register` con nombre «José Núñez Güell» y organización «Fundación Ñandú QA». 2) Decodificar el JWT. 3) `GET /api/users/me`.
**Datos:** owner.a@zezame.test
**Resultado esperado:** 200; refresh token solo en cookie HttpOnly; nombre intacto en JWT y en `/users/me`.
**Resultado obtenido:** 200; cookie `zezame_rt` HttpOnly; el JWT y `/users/me` contienen «José Núñez Güell» en UTF-8 correcto.
**Estado:** PASS
**Evidencia:** API-AUTH-01, API-AUTH-02, API-ENC-01, API-ENC-02
**Observaciones:** El backend codifica bien; el problema de tildes es solo del frontend (TEST-023).
**Recomendación:** —

**ID:** TEST-002
**Nombre:** Política de contraseñas en la API
**Objetivo:** Verificar qué exige el servidor.
**Precondiciones:** —
**Perfil:** Anónimo
**Pasos:** Registrar con «abcdefg1» (sin mayúscula) y con «Abcdefg1» (sin carácter especial).
**Datos:** nospecial@zezame.test
**Resultado esperado:** Rechazo de contraseñas que no cumplan la política publicada.
**Resultado obtenido:** Sin mayúscula → 400 «La contraseña debe incluir al menos una mayúscula.» Sin especial → 200 (aceptada). La política real es 8 caracteres + mayúscula + minúscula + número.
**Estado:** PASS
**Evidencia:** API-AUTH-05, API-AUTH-06
**Observaciones:** La política es coherente entre front y back, pero no se comunica (TEST-003).
**Recomendación:** Publicar la política en todos los formularios (feedback 8).

**ID:** TEST-003
**Nombre:** Requisitos de contraseña visibles al registrarse
**Objetivo:** Comprobar que el usuario conoce los requisitos antes de equivocarse.
**Precondiciones:** Landing abierta, modal «Crear cuenta».
**Perfil:** Anónimo
**Pasos:** Abrir el registro y observar el campo de contraseña antes de escribir.
**Datos:** —
**Resultado esperado:** Lista de requisitos visible con validación en vivo.
**Resultado obtenido:** No se muestran requisitos; solo aparece un error tras enviar. En reset e invitación los requisitos aparecen uno a uno según se incumplen.
**Estado:** FAIL
**Evidencia:** 15-reset-requisitos-uno-a-uno.jpg, 13-invitacion-sin-ojo.jpg
**Observaciones:** Feedback 8 reproducido.
**Recomendación:** Componente compartido de «requisitos de contraseña» con checklist en vivo.

**ID:** TEST-004
**Nombre:** Login con credenciales incorrectas
**Objetivo:** Evitar enumeración de usuarios.
**Precondiciones:** Cuenta existente.
**Perfil:** Anónimo
**Pasos:** Login con contraseña errónea; login con email inexistente.
**Datos:** owner.a@zezame.test / email aleatorio
**Resultado esperado:** 401 con el mismo mensaje genérico.
**Resultado obtenido:** 401 «Credenciales inválidas» en ambos casos.
**Estado:** PASS
**Evidencia:** API-AUTH-07, API-AUTH-08
**Observaciones:** —
**Recomendación:** —

**ID:** TEST-005
**Nombre:** Refresh con rotación y protección CSRF
**Objetivo:** Validar el ciclo de sesión.
**Precondiciones:** Sesión iniciada (cookie `zezame_rt`).
**Perfil:** Owner A
**Pasos:** 1) `POST /auth/refresh` sin cabecera `X-Requested-With`. 2) Con la cabecera. 3) Reutilizar la cookie anterior. 4) Intentar usar la cookie nueva.
**Datos:** —
**Resultado esperado:** 403; 200 con cookie rotada; 401; 401 (revocación de toda la familia).
**Resultado obtenido:** 403; 200 rotada; 401; 401.
**Estado:** PASS
**Evidencia:** API-AUTH-09 a API-AUTH-12
**Observaciones:** Buen diseño (detección de reutilización).
**Recomendación:** —

**ID:** TEST-006
**Nombre:** Manipulación del access token
**Objetivo:** Rechazar tokens alterados.
**Precondiciones:** Token válido.
**Perfil:** Owner A
**Pasos:** Cambiar un carácter de la firma; generar token con `alg=none`; llamar sin token.
**Datos:** —
**Resultado esperado:** 401 en los tres casos.
**Resultado obtenido:** 401 en los tres casos.
**Estado:** PASS
**Evidencia:** API-AUTH-13, API-AUTH-14, API-AUTH-15
**Observaciones:** —
**Recomendación:** —

**ID:** TEST-007
**Nombre:** Cierre de sesión
**Objetivo:** Que el logout invalide la sesión.
**Precondiciones:** Sesión iniciada.
**Perfil:** Employee A
**Pasos:** 1) `POST /auth/logout`. 2) `POST /auth/refresh`. 3) Llamar a `/users/me` con el access token previo al logout.
**Datos:** —
**Resultado esperado:** 204; 401; 401.
**Resultado obtenido:** 204; 401; **200** (el access token sigue válido hasta su caducidad de 15 min).
**Estado:** FAIL
**Evidencia:** API-AUTH-18, API-AUTH-19, API-AUTH-20
**Observaciones:** Riesgo bajo: el token solo vive en memoria del navegador y caduca en 15 min. Comportamiento habitual en JWT sin lista de revocación.
**Recomendación:** Aceptar y documentar, o comprobar un «security stamp»/versión de sesión en `TenantResolutionMiddleware` (ya consulta la BD en cada petición).

**ID:** TEST-008
**Nombre:** Bloqueo por fuerza bruta
**Objetivo:** Bloquear la cuenta tras intentos fallidos.
**Precondiciones:** Cuenta activa.
**Perfil:** Anónimo
**Pasos:** 5 logins fallidos y luego uno con la contraseña correcta.
**Datos:** employee.a@zezame.test
**Resultado esperado:** 429 incluso con la contraseña buena, con mensaje claro.
**Resultado obtenido:** 429 «Demasiados intentos fallidos. Vuelve a intentarlo en 15 min o restablece tu contraseña.»
**Estado:** PASS
**Evidencia:** API-LOCK-01
**Observaciones:** El reset de contraseña desbloquea la cuenta (API-RST-09).
**Recomendación:** —

**ID:** TEST-009
**Nombre:** Recuperación de contraseña de extremo a extremo (API)
**Objetivo:** Reproducir el feedback 3 («recuperación de contraseña rota»).
**Precondiciones:** Cuenta bloqueada de TEST-008. Email en modo Log.
**Perfil:** Anónimo
**Pasos:** 1) `forgot-password` con email inexistente. 2) Con email existente. 3) Leer el enlace del log. 4) Pedir otro enlace y probar el primero. 5) Token inventado. 6) Contraseña débil. 7) Reset válido. 8) Reutilizar enlace. 9) Login.
**Datos:** employee.a@zezame.test
**Resultado esperado:** 204 neutro, enlace generado, enlaces antiguos invalidados, 400 en errores, 204 en reset válido, login correcto.
**Resultado obtenido:** Todo según lo esperado.
**Estado:** PASS
**Evidencia:** API-RST-01 a API-RST-09
**Observaciones:** **En local funciona.** En producción no se pudo verificar (ver TEST-010 y sección 8). Causas probables del fallo reportado: el envío por Resend se hace en modo «best-effort» (`TrySendAsync` traga el error), dominio emisor no verificado, o `FRONTEND_URL` mal configurada (el enlace apunta a localhost por defecto).
**Recomendación:** Registrar/alertar fallos de envío; comprobar dominio en Resend y `FRONTEND_URL` del despliegue.

**ID:** TEST-010
**Nombre:** Recuperación de contraseña desde la UI
**Objetivo:** Validar el flujo que ve el usuario.
**Precondiciones:** Modal de login abierto.
**Perfil:** Anónimo
**Pasos:** Pulsar «¿Has olvidado tu contraseña?» sin escribir email; luego con email; abrir el enlace del log en `/reset-password`.
**Datos:** —
**Resultado esperado:** Pantalla propia para pedir el email, confirmación visible y errores comunicados; en el reset, icono de ojo y requisitos visibles.
**Resultado obtenido:** El enlace exige escribir antes el email en el campo de login; los errores (incluido el 429) se silencian; en `/reset-password` no hay ojo y los requisitos se descubren uno a uno; el cliente solo valida longitud ≥ 8.
**Estado:** FAIL
**Evidencia:** 15-reset-requisitos-uno-a-uno.jpg
**Observaciones:** Explica por qué los usuarios perciben la función como «rota».
**Recomendación:** Página `/forgot-password`, mensajes de éxito/error explícitos, mismo componente de contraseña que en el registro.

**ID:** TEST-011
**Nombre:** Verificación de email
**Objetivo:** Validar el enlace de verificación.
**Precondiciones:** Cuenta recién registrada.
**Perfil:** Owner A
**Pasos:** Abrir el enlace del log; reutilizarlo.
**Datos:** —
**Resultado esperado:** 204; 400.
**Resultado obtenido:** 204; 400.
**Estado:** PASS
**Evidencia:** API-AUTH-16, API-AUTH-17
**Observaciones:** —
**Recomendación:** —

**ID:** TEST-012
**Nombre:** Cambio de contraseña
**Objetivo:** Validar el cambio desde el perfil.
**Precondiciones:** Sesión iniciada en dos clientes.
**Perfil:** Employee A
**Pasos:** Cambiar con contraseña actual errónea; con contraseña débil; correctamente; refrescar la otra sesión.
**Datos:** —
**Resultado esperado:** 401; 400; 204; 401 en la otra sesión.
**Resultado obtenido:** 401; 400; 204; 401.
**Estado:** PASS
**Evidencia:** API-PWD-01 a API-PWD-05
**Observaciones:** —
**Recomendación:** —

**ID:** TEST-013
**Nombre:** Presentación del modal de login
**Objetivo:** Comprobar que el modal se ve completo.
**Precondiciones:** Landing en escritorio (1366×800).
**Perfil:** Anónimo
**Pasos:** Pulsar «Iniciar sesión».
**Datos:** —
**Resultado esperado:** Modal completo y centrado.
**Resultado obtenido:** El contenido aparece recortado: el contenedor con `overflow:hidden` tiene `scrollLeft=80`, `scrollTop=80` por las manchas decorativas y `scrollHeight` 740 > altura 662.
**Estado:** FAIL
**Evidencia:** 02-modal-login-recortado.jpg, 02b-modal-login-recortado.png
**Observaciones:** Primera impresión del producto.
**Recomendación:** Recolocar las formas decorativas con `position:absolute` dentro de un contenedor `overflow:clip` y permitir scroll vertical del modal.

### 4.2 Organizaciones, usuarios y roles

**ID:** TEST-014
**Nombre:** Invitar y aceptar por API
**Objetivo:** Validar el ciclo de invitación.
**Precondiciones:** Owner A con plazas libres.
**Perfil:** Owner A
**Pasos:** Invitar como Admin, Manager y Employee; previsualizar; aceptar; reutilizar el enlace.
**Datos:** admin.a, manager.a, employee.a, employee2.a, employee.b
**Resultado esperado:** 200/200/200/409.
**Resultado obtenido:** Según lo esperado en las 5 invitaciones.
**Estado:** PASS
**Evidencia:** API-INV-01a a API-INV-05d
**Observaciones:** —
**Recomendación:** —

**ID:** TEST-015
**Nombre:** Aceptar invitación desde la UI
**Objetivo:** Reproducir el feedback 7 (ojo para ver la contraseña).
**Precondiciones:** Invitación de Owner B a nuevo.b@zezame.test.
**Perfil:** Invitado
**Pasos:** Abrir `/accept-invitation?token=…`, rellenar nombre «Núria Ibáñez» y contraseña, aceptar.
**Datos:** nuevo.b@zezame.test
**Resultado esperado:** Ojo para mostrar la contraseña, confirmación, requisitos visibles, nombre bien mostrado tras entrar.
**Resultado obtenido:** Sin ojo, sin confirmación, requisitos solo tras error. La invitación se acepta, pero en la cabecera aparece «NÃºria».
**Estado:** FAIL
**Evidencia:** 13-invitacion-sin-ojo.jpg, 14-invitada-tildes-rotas.jpg
**Observaciones:** Feedback 7, 8 y 9 reproducidos.
**Recomendación:** Reutilizar el campo con ojo del login y el componente de requisitos.

**ID:** TEST-016
**Nombre:** Jerarquía de roles
**Objetivo:** Que nadie gestione roles iguales o superiores.
**Precondiciones:** Organización A completa.
**Perfil:** Admin, Manager, Employee
**Pasos:** Admin invita a Admin; Manager y Employee invitan; Employee lista miembros; Manager cambia un rol; Admin asciende/degrada a Employee2; Admin degrada al Owner, se cambia su propio rol y asigna Owner.
**Datos:** —
**Resultado esperado:** 403, 403, 403, 403, 403, 200/200, 403, 400, 400. Manager puede listar miembros (200).
**Resultado obtenido:** Idéntico.
**Estado:** PASS
**Evidencia:** API-ROLE-01 a API-ROLE-11
**Observaciones:** —
**Recomendación:** —

**ID:** TEST-017
**Nombre:** Límite de plazas del plan
**Objetivo:** Validar el bloqueo comercial por plazas.
**Precondiciones:** Plan Gratis con 5 usuarios activos.
**Perfil:** Owner A
**Pasos:** Invitar a un sexto usuario.
**Datos:** —
**Resultado esperado:** Rechazo con mensaje accionable.
**Resultado obtenido:** 409 «Has alcanzado el límite de 5 plazas del plan Gratis…».
**Estado:** PASS
**Evidencia:** API-SEAT-01
**Observaciones:** —
**Recomendación:** —

**ID:** TEST-018
**Nombre:** Desactivar y reactivar miembros
**Objetivo:** Efecto inmediato de la desactivación.
**Precondiciones:** Employee2 con sesión.
**Perfil:** Admin A
**Pasos:** Desactivar; usar su access token; intentar login; reactivar.
**Datos:** employee2.a
**Resultado esperado:** 200; 401; 401; 200.
**Resultado obtenido:** Idéntico.
**Estado:** PASS
**Evidencia:** API-MEM-01 a API-MEM-04
**Observaciones:** —
**Recomendación:** —

**ID:** TEST-019
**Nombre:** Eliminar un miembro
**Objetivo:** Poder dar de baja definitiva (RGPD, rotación de plantilla).
**Precondiciones:** —
**Perfil:** Owner A
**Pasos:** `DELETE /api/members/{id}`.
**Datos:** —
**Resultado esperado:** Baja (lógica o anonimización).
**Resultado obtenido:** 404: no existe endpoint; solo hay desactivación. Tampoco existe «eliminar mi cuenta» (el botón de Ajustes no hace nada).
**Estado:** FAIL
**Evidencia:** API-MEM-05; revisión de `MembersController`
**Observaciones:** No implementado. Relevante para el derecho de supresión del RGPD.
**Recomendación:** Baja con anonimización y conservación de registros horarios según obligación legal.

**ID:** TEST-020
**Nombre:** Email ya registrado en otra organización
**Objetivo:** Comprobar la regla de unicidad.
**Precondiciones:** employee.b existe en B.
**Perfil:** Owner A
**Pasos:** Invitar a un email de B.
**Datos:** —
**Resultado esperado:** Rechazo explicado.
**Resultado obtenido:** 409 «Ese email ya tiene una cuenta en Zezame y no puede unirse a otra organización.»
**Estado:** PASS
**Evidencia:** API-INV-06
**Observaciones:** Decisión de producto: impide que un consultor trabaje para varias organizaciones.
**Recomendación:** Valorar multi-organización por usuario a medio plazo.

**ID:** TEST-021
**Nombre:** Visualización de nombres con tildes
**Objetivo:** Reproducir el feedback 9.
**Precondiciones:** Usuarios y organización con caracteres especiales.
**Perfil:** Owner A, Manager A, invitada B
**Pasos:** Iniciar sesión y mirar el saludo, la cabecera y la tarjeta lateral; comparar con Equipo y Ajustes.
**Datos:** José Núñez Güell, Fundación Ñandú QA, Íñigo Ramírez
**Resultado esperado:** Texto correcto en toda la app.
**Resultado obtenido:** Saludo, chip de organización y tarjeta lateral muestran «JosÃ©», «FundaciÃ³n Ã‘andÃº», «Ã�Ã±igo». Equipo y Ajustes (datos que vienen de la API) se ven bien.
**Estado:** FAIL
**Evidencia:** 03-tildes-rotas-dashboard-owner.jpg, 14-invitada-tildes-rotas.jpg, 25-manager-proyectos-xss-escapado.jpg
**Observaciones:** Causa raíz: `auth.service.ts` → `setUserFromToken` decodifica el payload del JWT con `atob`, que devuelve bytes Latin-1, no UTF-8.
**Recomendación:** Decodificar con `TextDecoder('utf-8')` sobre los bytes base64url, o tomar nombre y organización de `/users/me`.

**ID:** TEST-022
**Nombre:** Foto de perfil
**Objetivo:** Feedback 13.
**Precondiciones:** —
**Perfil:** Cualquiera
**Pasos:** Ajustes › Perfil › «Cambiar foto».
**Datos:** —
**Resultado esperado:** Subir y ver la foto.
**Resultado obtenido:** El botón no hace nada; el avatar se genera con dicebear a partir del nombre. No hay almacenamiento de ficheros en el backend.
**Estado:** FAIL
**Evidencia:** Revisión de `settings.html` y `dashboard.ts`
**Observaciones:** No implementado.
**Recomendación:** Ver ROADMAP (FB-13).

### 4.3 Aislamiento multi-tenant y plataforma

**ID:** TEST-023
**Nombre:** Organización B intenta acceder a recursos de A
**Objetivo:** Validar el aislamiento entre clientes.
**Precondiciones:** IDs reales de proyecto, tarea, entrada, miembro, invitación y notificación de A.
**Perfil:** Owner B (y Manager A en el caso inverso)
**Pasos:** GET/PUT/DELETE/POST sobre cada recurso de A con el token de B; listados de B.
**Datos:** 21 combinaciones (ver sección 5)
**Resultado esperado:** 403/404 sin filtrar datos; listados solo con datos propios.
**Resultado obtenido:** 22 de 22 correctos (404 o 403). Los listados de B solo contienen datos de B.
**Estado:** PASS
**Evidencia:** API-MT-01 a API-MT-22
**Observaciones:** Filtros globales de EF por `OrganizationId` + comprobaciones en servicios.
**Recomendación:** Añadir estos casos a la suite automatizada.

**ID:** TEST-024
**Nombre:** Fuga de datos entre usuarios en el mismo navegador
**Objetivo:** Que al cambiar de usuario no se vean datos del anterior.
**Precondiciones:** Lucía con 00:01:45 registrados hoy.
**Perfil:** Employee A → Owner A
**Pasos:** 1) Entrar como Lucía y ver «Hoy». 2) Cerrar sesión. 3) Sin recargar, entrar como Owner A.
**Datos:** —
**Resultado esperado:** El Owner ve sus propios datos (0).
**Resultado obtenido:** El Owner ve el «Hoy» de Lucía (00:01:45). Tras recargar la página se corrige. También al revés: Lucía veía 0 por caché obsoleta.
**Estado:** FAIL
**Evidencia:** 16-lucia-hoy-cache-obsoleta.jpg, 17-lucia-tras-recargar.jpg, 18-fuga-cache-owner-ve-datos-lucia.jpg
**Observaciones:** `TimeService` (frontend) es un singleton con `listCache` (`shareReplay`) y `currentSubject` que no se limpian en el logout. Es una fuga de privacidad en ordenadores compartidos y produce datos incorrectos.
**Recomendación:** Limpiar todas las cachés y estados al cerrar sesión (o forzar recarga completa).

**ID:** TEST-025
**Nombre:** Administración de plataforma
**Objetivo:** Validar métricas, suspensión y auditoría.
**Precondiciones:** platform.qa creado con el Migrator.
**Perfil:** Admin de plataforma; Owner A
**Pasos:** Owner A pide métricas; admin de plataforma entra, ve métricas, busca organizaciones, intenta ver proyectos de clientes, suspende B sin motivo y con motivo, comprueba que B pierde acceso, reactiva y revisa la auditoría.
**Datos:** —
**Resultado esperado:** 403; 200; 200; 0 proyectos; 400; 200; 401; 200; auditoría con ambas acciones.
**Resultado obtenido:** Idéntico.
**Estado:** PASS
**Evidencia:** API-PLAT-01 a API-PLAT-10
**Observaciones:** La pantalla `/platform` del frontend no se revisó visualmente.
**Recomendación:** —

### 4.4 Proyectos y tareas

**ID:** TEST-026
**Nombre:** Permisos sobre proyectos
**Objetivo:** Validar quién crea, edita y ve.
**Precondiciones:** —
**Perfil:** Employee, Manager, Owner B
**Pasos:** Employee crea; Manager crea, añade a Lucía y edita; Lucía consulta y edita; Employee no miembro consulta.
**Datos:** —
**Resultado esperado:** 403; 200/204/200; 200/403; 404.
**Resultado obtenido:** Idéntico.
**Estado:** PASS
**Evidencia:** API-PRJ-01 a API-PRJ-08
**Observaciones:** —
**Recomendación:** —

**ID:** TEST-027
**Nombre:** Owner y Admin ven los proyectos de su organización
**Objetivo:** Visibilidad de dirección.
**Precondiciones:** Dos proyectos en A creados por el Manager.
**Perfil:** Owner A, Admin A
**Pasos:** Abrir Proyectos.
**Datos:** —
**Resultado esperado:** Ver los 2 proyectos de la organización.
**Resultado obtenido:** 0 proyectos. El Manager (creador) sí ve los 2.
**Estado:** FAIL
**Evidencia:** 24-tablet-owner-cero-proyectos.jpg, 25-manager-proyectos-xss-escapado.jpg
**Observaciones:** `ProjectRepository.GetAllWithStatsAsync` filtra por `OwnerId` o pertenencia, sin excepción para Owner/Admin. Bloquea la supervisión del negocio.
**Recomendación:** Owner/Admin ven todos los proyectos de la organización.

**ID:** TEST-028
**Nombre:** Ciclo de vida de tareas
**Objetivo:** Crear, asignar, editar, cambiar estado y borrar tareas.
**Precondiciones:** Proyecto A.
**Perfil:** Manager A, Employee A
**Pasos:** Manager crea tarea asignada a Lucía; Lucía intenta crear; Lucía lista; PUT/PATCH status/DELETE de la tarea.
**Datos:** «Diseñar cartelería»
**Resultado esperado:** 200; 403; 1 tarea; edición, cambio de estado y borrado disponibles.
**Resultado obtenido:** 200; 403; 1 tarea; **404 en PUT, PATCH y DELETE** (no existen).
**Estado:** FAIL
**Evidencia:** API-TSK-01 a API-TSK-04
**Observaciones:** Las tareas no se pueden completar ni corregir; el porcentaje de progreso de proyectos queda en 0 %.
**Recomendación:** CRUD completo y estados (pendiente/en curso/hecha).

**ID:** TEST-029
**Nombre:** Crear o elegir tarea desde el botón «+»
**Objetivo:** Feedback 6.
**Precondiciones:** Empleado con una tarea asignada.
**Perfil:** Employee A
**Pasos:** Pulsar «+» en el temporizador.
**Datos:** —
**Resultado esperado:** Ver mis tareas asignadas y poder crear una nueva real.
**Resultado obtenido:** El diálogo lista actividades del proyecto seleccionado (no «mis tareas»); «Crea una nueva» solo guarda texto libre como descripción; `ActivityService.create` no se usa en el frontend.
**Estado:** FAIL
**Evidencia:** 04-dialogo-mas-sin-tareas.jpg
**Observaciones:** Feedback 6 reproducido.
**Recomendación:** Ver ROADMAP (FB-06).

**ID:** TEST-030
**Nombre:** XSS almacenado en nombre de proyecto
**Objetivo:** Comprobar el escape en la UI.
**Precondiciones:** Proyecto con nombre `<img src=x onerror=alert('xss')>` y descripción `<script>alert(1)</script>`.
**Perfil:** Manager A
**Pasos:** Abrir Proyectos; inspeccionar el DOM.
**Datos:** —
**Resultado esperado:** Se muestra como texto, sin ejecutar.
**Resultado obtenido:** Se muestra como texto; 0 elementos `<img src="x">` y 0 `<script>` en `main`; ninguna alerta.
**Estado:** PASS
**Evidencia:** API-SEC-06, 25-manager-proyectos-xss-escapado.jpg
**Observaciones:** La API almacena el HTML sin sanear; correcto mientras todos los consumidores escapen (exportaciones CSV/PDF futuras incluidas).
**Recomendación:** Mantener el escape y neutralizar fórmulas (`=`, `+`, `-`, `@`) en exportaciones a hojas de cálculo.

### 4.5 Temporizador y registros de tiempo

**ID:** TEST-031
**Nombre:** Ciclo iniciar/pausar/reanudar/detener (API)
**Objetivo:** Validar el temporizador.
**Precondiciones:** Lucía sin temporizador activo.
**Perfil:** Employee A
**Pasos:** Pausar sin temporizador; iniciar con proyecto y tarea; iniciar otro; esperar ~65 s y pausar; esperar ~65 s y reanudar; esperar ~40 s y detener.
**Datos:** —
**Resultado esperado:** 409; 200; 400; 200; 200; 200.
**Resultado obtenido:** Idéntico.
**Estado:** PASS
**Evidencia:** API-TIME-07 a API-TIME-12
**Observaciones:** Ver TEST-032 y TEST-033 para los defectos de datos.
**Recomendación:** —

**ID:** TEST-032
**Nombre:** El tramo reanudado conserva proyecto y tarea
**Objetivo:** Imputación correcta tras una pausa.
**Precondiciones:** TEST-031.
**Perfil:** Employee A
**Pasos:** Consultar las entradas creadas.
**Datos:** —
**Resultado esperado:** El tramo posterior a la reanudación tiene el mismo proyecto y tarea.
**Resultado obtenido:** Proyecto = null, tarea = null, descripción «Trabajo reanudado».
**Estado:** FAIL
**Evidencia:** API-CALC-02; `TimeService.ResumeAsync`
**Observaciones:** Todo el tiempo tras una pausa cae en «Otros» en el informe por proyecto.
**Recomendación:** Copiar `ProjectId`, `ActivityId` y descripción del tramo anterior.

**ID:** TEST-033
**Nombre:** Precisión de las duraciones
**Objetivo:** Que no se pierda tiempo.
**Precondiciones:** TEST-031 (65 s + 40 s de trabajo reales) y prueba de UI (15 s + 6 s + 5 s).
**Perfil:** Employee A
**Pasos:** Consultar `durationMin` e informe del día.
**Datos:** —
**Resultado esperado:** 105 s ≈ 2 min (o almacenamiento en segundos).
**Resultado obtenido:** 1 min en total; el tramo de 40 s se guarda como 0. En la prueba de UI los tres tramos tienen `durationmin = 0`.
**Estado:** FAIL
**Evidencia:** API-CALC-03, API-TIME-12
**Observaciones:** `DurationMin = (int)TotalMinutes` trunca. Cada tramo pierde de media 30 s; con pausas frecuentes la pérdida es acumulativa. Inaceptable si se factura por horas.
**Recomendación:** Guardar segundos (o calcular siempre desde `StartTime/EndTime`) y redondear solo al mostrar.

**ID:** TEST-034
**Nombre:** Persistencia del temporizador tras recargar
**Objetivo:** No perder la sesión en curso.
**Precondiciones:** Temporizador en marcha.
**Perfil:** Employee A
**Pasos:** Recargar la página.
**Datos:** —
**Resultado esperado:** El contador continúa.
**Resultado obtenido:** Continúa con el tiempo correcto.
**Estado:** PASS
**Evidencia:** 19-temporizador-tras-recarga.jpg
**Observaciones:** —
**Recomendación:** —

**ID:** TEST-035
**Nombre:** Pausa frente a Stop en la UI
**Objetivo:** Feedback 18.
**Precondiciones:** Temporizador en marcha.
**Perfil:** Employee A
**Pasos:** Pausar, observar contadores; detener; observar «Hoy».
**Datos:** —
**Resultado esperado:** Diferencia clara entre pausa (descanso) y stop (fin de jornada); la pausa no cuenta como trabajo.
**Resultado obtenido:** En la UI la pausa no suma al contador de trabajo, pero en el backend `totalHours` incluye las pausas y la productividad = trabajo / (trabajo + pausa). «Hoy» no incluye la sesión en curso. No hay explicación de la diferencia en la UI.
**Estado:** FAIL
**Evidencia:** 20-temporizador-en-pausa.jpg, 21-temporizador-detenido.jpg, sección 6
**Observaciones:** Feedback 18 reproducido.
**Recomendación:** Ver ROADMAP (FB-18).

**ID:** TEST-036
**Nombre:** Indicadores del panel del temporizador
**Objetivo:** Que las cifras del panel sean reales (feedback 16 y 17).
**Precondiciones:** Usuario con horas en el mes.
**Perfil:** Employee A, Owner A
**Pasos:** Mirar Semana, Mes, Productividad, Meta diaria, Actividad reciente y racha.
**Datos:** —
**Resultado esperado:** Datos calculados.
**Resultado obtenido:** Semana y Mes siempre «Nada»; Productividad 0 %; meta diaria fija de 6 h; «Actividad reciente» es una lista fija en el código (`mockRecentActivity`); «12 días de racha» y nivel «Pro Timer» son ficticios e iguales para todos.
**Estado:** FAIL
**Evidencia:** 03-tildes-rotas-dashboard-owner.jpg, 17-lucia-tras-recargar.jpg; `timer.ts`, `dashboard.ts`
**Observaciones:** Mostrar datos inventados a un cliente es un problema de confianza.
**Recomendación:** Conectar a `/reports/*` o retirar los widgets hasta que sean reales.

**ID:** TEST-037
**Nombre:** Validación de entradas manuales
**Objetivo:** Evitar datos imposibles.
**Precondiciones:** —
**Perfil:** Employee A
**Pasos:** Crear 09:00–10:30; 10:00–11:00 (solape); una en junio de 2027; una de 456 h; una con fin < inicio.
**Datos:** —
**Resultado esperado:** 200; 400; 400; 400; 400.
**Resultado obtenido:** 200; **200**; **200**; **200**; 400. El informe del 1 de diciembre suma 150 min (cuenta el solape dos veces).
**Estado:** FAIL
**Evidencia:** API-TIME-01 a API-TIME-05, API-CALC-01
**Observaciones:** Permite inflar horas sin control.
**Recomendación:** Rechazar solapes, futuras y entradas > 24 h (o configurable); auditar entradas manuales.

**ID:** TEST-038
**Nombre:** Corregir o borrar registros de tiempo
**Objetivo:** Feedback 14.
**Precondiciones:** Entrada existente.
**Perfil:** Employee A
**Pasos:** PUT, PATCH y DELETE sobre `/timeEntries/{id}`; buscar edición en el calendario.
**Datos:** —
**Resultado esperado:** Edición con auditoría (y aprobación si procede).
**Resultado obtenido:** 404 en los tres métodos; el calendario solo permite añadir.
**Estado:** FAIL
**Evidencia:** API-TIME-06, 11-calendario-dia2-entradas.jpg
**Observaciones:** Un olvido de «Stop» deja horas falsas para siempre.
**Recomendación:** Ver ROADMAP (FB-14).

**ID:** TEST-039
**Nombre:** Diálogo de entrada manual y controles de formulario
**Objetivo:** Feedback 5 (CSS de desplegables y calendarios).
**Precondiciones:** Calendario abierto.
**Perfil:** Employee A
**Pasos:** Abrir «Añadir entrada».
**Datos:** —
**Resultado esperado:** Controles con el estilo de la app.
**Resultado obtenido:** `<select>`, `<input type=date>` y `<input type=time>` nativos del navegador; no hay selector de tarea.
**Estado:** FAIL
**Evidencia:** 12-dialogo-entrada-manual-controles-nativos.jpg
**Observaciones:** Feedback 5 reproducido.
**Recomendación:** Componentes propios de select/fecha/hora (o librería coherente con Tailwind).

### 4.6 Informes

**ID:** TEST-040
**Nombre:** Cálculos del resumen mensual
**Objetivo:** Comparar con un resultado conocido.
**Precondiciones:** Escenario de la sección 6.
**Perfil:** employee2.a
**Pasos:** `GET /reports/summary|calendar|weekly|by-project?month=2026-11` y la página Reportes.
**Datos:** 675 min de trabajo, 45 min de pausa
**Resultado esperado:** Horas trabajadas 11,25 (11 h 15 min).
**Resultado obtenido:** `totalHours` 12 (suma pausas); `focusHours` 11,2; día 3 = 3,2; semanas 9,2 y 2. La UI y el CSV muestran lo mismo.
**Estado:** FAIL
**Evidencia:** calculo-respuestas-api-noviembre-2026.json, 08-reportes-noviembre-2026.jpg, export-csv-noviembre-2026.csv
**Observaciones:** Ver sección 6.
**Recomendación:** «Horas trabajadas» sin pausas; mostrar HH:mm; redondeo solo de presentación.

**ID:** TEST-041
**Nombre:** Día de una entrada que cruza medianoche / zona horaria
**Objetivo:** Asignación al día correcto.
**Precondiciones:** Entrada 2026-11-10 23:30 → 2026-11-11 01:30 UTC (en Madrid: 11-nov 00:30–02:30).
**Perfil:** employee2.a
**Pasos:** Ver el calendario y `/reports/day` del 10 y 11.
**Datos:** —
**Resultado esperado:** Día 11 en hora local (o reparto 30/90 min por día).
**Resultado obtenido:** Todo en el día 10 (2 h); día 11 = 0.
**Estado:** FAIL
**Evidencia:** 10-calendario-dia10-entrada-medianoche.png, calculo-respuestas-api-noviembre-2026.json
**Observaciones:** Se agrupa por `StartTime.Day` en UTC; la zona horaria del usuario es texto libre y no se usa.
**Recomendación:** Zona horaria IANA por organización/usuario y agrupar en hora local.

**ID:** TEST-042
**Nombre:** Informe de otro usuario por rango de fechas
**Objetivo:** Feedback 10.
**Precondiciones:** Lucía con horas.
**Perfil:** Owner A
**Pasos:** `GET /reports/summary?userId=<Lucía>&from=…&to=…` y `/reports/users/{id}`.
**Datos:** —
**Resultado esperado:** Informe de Lucía.
**Resultado obtenido:** 200 con los datos del propio Owner (`userId` se ignora); 404 en la ruta por usuario.
**Estado:** FAIL
**Evidencia:** API-REP-04
**Observaciones:** No implementado. Los informes son siempre del usuario actual y por mes.
**Recomendación:** Ver ROADMAP (FB-10, FB-11).

**ID:** TEST-043
**Nombre:** Periodos rápidos
**Objetivo:** Feedback 11.
**Precondiciones:** Página Reportes.
**Perfil:** Cualquiera
**Pasos:** Buscar «Esta semana», «Mes pasado», «Trimestre», rango personalizado.
**Datos:** —
**Resultado esperado:** Selectores rápidos.
**Resultado obtenido:** Solo navegación mes a mes.
**Estado:** FAIL
**Evidencia:** 08-reportes-noviembre-2026.jpg
**Observaciones:** No implementado.
**Recomendación:** Ver ROADMAP (FB-11).

**ID:** TEST-044
**Nombre:** Exportación CSV
**Objetivo:** Validar la exportación existente.
**Precondiciones:** Reportes de noviembre de 2026.
**Perfil:** employee2.a
**Pasos:** Pulsar «Exportar».
**Datos:** —
**Resultado esperado:** Fichero con datos coherentes.
**Resultado obtenido:** CSV resumido generado en el cliente, separado por comas, horas decimales con punto y textos como «12h». Coincide con la UI.
**Estado:** PASS
**Evidencia:** export-csv-noviembre-2026.csv
**Observaciones:** En Excel con configuración regional española, la coma como separador y el punto decimal dan problemas; no incluye el detalle de entradas.
**Recomendación:** Ver TEST-045.

**ID:** TEST-045
**Nombre:** Exportación Excel en HH:mm y PDF
**Objetivo:** Feedback 1 y 12.
**Precondiciones:** —
**Perfil:** Owner A
**Pasos:** `GET /reports/export?format=xlsx` y `format=pdf`; buscar opciones en la UI.
**Datos:** —
**Resultado esperado:** Ficheros descargables.
**Resultado obtenido:** 404 en ambos; la UI solo ofrece CSV.
**Estado:** FAIL
**Evidencia:** API-REP-06
**Observaciones:** No implementado.
**Recomendación:** Ver ROADMAP (FB-01, FB-12).

**ID:** TEST-046
**Nombre:** Ranking del equipo
**Objetivo:** Permisos del informe de equipo.
**Precondiciones:** —
**Perfil:** Employee, Manager, Owner A, Owner B
**Pasos:** `GET /reports/team`.
**Datos:** —
**Resultado esperado:** 403 Employee; 200 Manager/Owner; B no ve personas de A.
**Resultado obtenido:** Idéntico.
**Estado:** PASS
**Evidencia:** API-REP-01 a API-REP-03, API-MT-22
**Observaciones:** El Manager solo ve compañeros de sus proyectos.
**Recomendación:** —

### 4.7 Funcionalidades solicitadas sin implementar

**ID:** TEST-047
**Nombre:** Usuarios conectados en tiempo real
**Objetivo:** Feedback 15.
**Precondiciones:** —
**Perfil:** Owner A
**Pasos:** Revisar Equipo y el hub SignalR.
**Datos:** —
**Resultado esperado:** Indicador de quién está trabajando ahora.
**Resultado obtenido:** No existe. `TimeHub` solo sincroniza el temporizador del propio usuario.
**Estado:** FAIL
**Evidencia:** 05-equipo-owner.jpg; revisión de código
**Observaciones:** No implementado.
**Recomendación:** Ver ROADMAP (FB-15).

**ID:** TEST-048
**Nombre:** Cumpleaños
**Objetivo:** Feedback 2.
**Precondiciones:** —
**Perfil:** Cualquiera
**Pasos:** Buscar fecha de nacimiento en perfil y avisos.
**Datos:** —
**Resultado esperado:** Campo opcional y aviso al equipo.
**Resultado obtenido:** No existe campo ni aviso.
**Estado:** FAIL
**Evidencia:** Revisión de la entidad `User` y de Ajustes
**Observaciones:** No implementado.
**Recomendación:** Ver ROADMAP (FB-02).

### 4.8 Facturación, ajustes y landing

**ID:** TEST-049
**Nombre:** Página de facturación real
**Objetivo:** Plan y plazas reales.
**Precondiciones:** Stripe desactivado.
**Perfil:** Owner A
**Pasos:** Abrir Facturación.
**Datos:** —
**Resultado esperado:** Plan Gratis, 5/5 plazas.
**Resultado obtenido:** Correcto. Checkout y portal no probados (Stripe sin claves).
**Estado:** PASS
**Evidencia:** 06-facturacion-real.jpg
**Observaciones:** Pagos: NOT TESTED (sección 8).
**Recomendación:** Probar con Stripe en modo test antes de vender.

**ID:** TEST-050
**Nombre:** Ajustes › pestaña Facturación
**Objetivo:** Coherencia con la facturación real.
**Precondiciones:** Organización en plan Gratis.
**Perfil:** Owner A
**Pasos:** Ajustes › Facturación.
**Datos:** —
**Resultado esperado:** Mismo plan que la página real o enlace a ella.
**Resultado obtenido:** Muestra «Plan Pro €9.99/mes», una tarjeta «VISA •••• 4242» y facturas inventadas.
**Estado:** FAIL
**Evidencia:** 07-ajustes-facturacion-falsa.jpg
**Observaciones:** **Crítico para vender:** un cliente vería un cargo y una tarjeta que no son suyos.
**Recomendación:** Eliminar la pestaña o redirigir a la página de Facturación real.

**ID:** TEST-051
**Nombre:** Controles sin funcionalidad en Ajustes
**Objetivo:** Detectar botones que no hacen nada.
**Precondiciones:** —
**Perfil:** Owner A
**Pasos:** Pulsar «Cambiar foto», «Activar» 2FA, «Eliminar cuenta»; cambiar notificaciones, zona horaria e idioma.
**Datos:** —
**Resultado esperado:** Acción real o control oculto.
**Resultado obtenido:** Los tres botones no hacen nada; las notificaciones solo se guardan en `localStorage`; zona horaria e idioma son texto libre sin efecto.
**Estado:** FAIL
**Evidencia:** Revisión de `settings.html`/`settings.ts`
**Observaciones:** —
**Recomendación:** Ocultar lo no implementado.

**ID:** TEST-052
**Nombre:** Landing pública
**Objetivo:** Contenido veraz y requisitos legales.
**Precondiciones:** —
**Perfil:** Anónimo
**Pasos:** Revisar la landing completa.
**Datos:** —
**Resultado esperado:** Sin cifras ni testimonios inventados; enlaces a privacidad, términos y cookies; enlaces internos que funcionen.
**Resultado obtenido:** Cifras «10K+», «4.9/5» y testimonios inventados; anuncia «App móvil» y recordatorios inexistentes; sin enlaces legales; «#pricing» no lleva a ninguna sección.
**Estado:** FAIL
**Evidencia:** 01-landing.jpg
**Observaciones:** Riesgo legal (publicidad engañosa, RGPD/LSSI).
**Recomendación:** Reescribir con datos reales y añadir páginas legales.

### 4.9 UX, responsive, accesibilidad e idioma

**ID:** TEST-053
**Nombre:** Idioma de la interfaz
**Objetivo:** Feedback 4 («Timer» en inglés).
**Precondiciones:** —
**Perfil:** Cualquiera
**Pasos:** Revisar menú y textos.
**Datos:** —
**Resultado esperado:** Todo en español.
**Resultado obtenido:** Menú «Timer», nivel «Pro Timer», «Tiempo focus».
**Estado:** FAIL
**Evidencia:** 25-manager-proyectos-xss-escapado.jpg
**Observaciones:** —
**Recomendación:** «Temporizador», «Tiempo de concentración»; centralizar textos (i18n).

**ID:** TEST-054
**Nombre:** Responsive móvil y tablet
**Objetivo:** Uso en 375×812 y 768×1024.
**Precondiciones:** —
**Perfil:** Owner A, Employee A
**Pasos:** Emular móvil y tablet en Dashboard, Equipo y Proyectos.
**Datos:** —
**Resultado esperado:** Sin desbordes horizontales.
**Resultado obtenido:** Dashboard en móvil desborda 13 px horizontalmente; Equipo en móvil y Proyectos en tablet se ven bien.
**Estado:** FAIL
**Evidencia:** 22-movil-dashboard-desborde.jpg, 23-movil-equipo.jpg, 24-tablet-owner-cero-proyectos.jpg
**Observaciones:** Defecto menor.
**Recomendación:** Revisar anchos fijos del dashboard.

**ID:** TEST-055
**Nombre:** Accesibilidad básica
**Objetivo:** Nombres accesibles en controles.
**Precondiciones:** —
**Perfil:** Cualquiera
**Pasos:** Leer el árbol de accesibilidad.
**Datos:** —
**Resultado esperado:** Todos los botones con nombre.
**Resultado obtenido:** Botones sin nombre: navegación lateral colapsada, flechas del calendario, cerrar modal, icono de ojo.
**Estado:** FAIL
**Evidencia:** Lectura del árbol de accesibilidad en el navegador
**Observaciones:** —
**Recomendación:** `aria-label` en botones de icono.

### 4.10 Seguridad general y pruebas automatizadas

**ID:** TEST-056
**Nombre:** Endurecimiento HTTP
**Objetivo:** CORS, cabeceras, tamaño de cuerpo, asignación masiva.
**Precondiciones:** —
**Perfil:** Varios
**Pasos:** Origen no permitido; cabeceras; cuerpo > 1 MB; `PUT /users/me` con `role`/`isPlatformAdmin`; email ya usado; ID mal formado; listado de entradas.
**Datos:** —
**Resultado esperado:** Sin ACAO; cabeceras seguras; 413; campos ignorados; 409; 400; solo entradas propias.
**Resultado obtenido:** Idéntico. Swagger accesible en Development.
**Estado:** PASS
**Evidencia:** API-SEC-01 a API-SEC-09
**Observaciones:** No se comprobó que Swagger esté desactivado en Production.
**Recomendación:** —

**ID:** TEST-057
**Nombre:** Suites automatizadas existentes
**Objetivo:** Estado de los tests del repositorio.
**Precondiciones:** Docker disponible (Testcontainers).
**Perfil:** —
**Pasos:** `dotnet test`; `ng test --watch=false --browsers=ChromeHeadless`.
**Datos:** —
**Resultado esperado:** Todo en verde.
**Resultado obtenido:** Backend 78/78 (55 s). Frontend 30/30.
**Estado:** PASS
**Evidencia:** Salida de consola de ambas ejecuciones
**Observaciones:** No hay tests E2E ni de los cálculos de informes con resultado conocido.
**Recomendación:** Incorporar `api_audit.py` (o equivalente en xUnit) y el escenario de cálculo a CI.

---

## 5. Pruebas de seguridad (multi-tenant y autorización)

Atacante: **Owner B** (org «Organización Beta QA») salvo indicación. Víctima: recursos de la org A. Los identificadores son UUID reales de la BD aislada, omitidos aquí. No se incluyen tokens.

| # | Endpoint | Método | Usuario | Organización | Identificador | Petición | Esperado | Obtenido |
|---|---|---|---|---|---|---|---|---|
| MT-01 | /api/activities | POST | Manager A | A | proyecto de A + Owner B como asignado | Crear tarea en A asignada a una persona de B | 404 | 404 |
| MT-02 | /api/projects/{id} | GET | Owner B | B | proyecto de A | Leer proyecto | 404 | 404 |
| MT-03 | /api/projects/{id} | PUT | Owner B | B | proyecto de A | Renombrar a «pwned» | 403/404 | 404 |
| MT-04 | /api/projects/{id} | DELETE | Owner B | B | proyecto de A | Borrar | 403/404 | 404 |
| MT-05 | /api/projects/{id}/members | GET | Owner B | B | proyecto de A | Listar miembros | 404 | 404 |
| MT-06 | /api/activities/by-project/{id} | GET | Owner B | B | proyecto de A | Listar tareas | 404 | 404 |
| MT-07 | /api/activities | POST | Owner B | B | proyecto de A | Crear tarea en un proyecto de A | 403/404 | 404 |
| MT-08 | /api/timeEntries/createManual | POST | Owner B | B | proyecto de A | Entrada manual imputada a un proyecto de A | 403/404 | 404 |
| MT-09 | /api/timeEntries/createManual | POST | Owner B | B | tarea de A | Entrada manual imputada a una tarea de A | 403/404 | 404 |
| MT-10 | /api/projects/{idB}/members/{userIdA} | POST | Owner B | B | usuario de A | Añadir a Lucía (A) a un proyecto de B | 403/404 | 403 |
| MT-11 | /api/members/{id}/role | PUT | Owner B | B | usuario de A | Cambiar rol de Lucía a Manager | 403/404 | 404 |
| MT-12 | /api/members/{id}/deactivate | POST | Owner B | B | usuario de A | Desactivar a Lucía | 403/404 | 404 |
| MT-13 | /api/projects/{idA}/members/{userIdB} | POST | Owner B | B | proyecto de A | Meter a una persona de B en un proyecto de A | 403/404 | 404 |
| MT-14 | /api/projects/{idA}/members/{userIdB} | POST | Manager A | A | usuario de B | Añadir a Berta (B) a un proyecto de A | 403/404 | 403 |
| MT-15 | /api/invitations/{id}/revoke | POST | Owner B | B | invitación de A | Revocar | 403/404 | 404 |
| MT-16 | /api/invitations/{id}/resend | POST | Owner B | B | invitación de A | Reenviar | 403/404 | 404 |
| MT-17 | /api/notifications/{id}/read | PATCH | Owner B | B | notificación de Lucía | Marcar leída | 404 | 404 |
| MT-18 | /api/notifications/{id} | DELETE | Owner B | B | notificación de Lucía | Borrar | 404 | 404 |
| MT-19 | /api/projects | GET | Owner B | B | — | Listar | solo B | solo «Proyecto B» |
| MT-20 | /api/members | GET | Owner B | B | — | Listar | solo B | owner.b, employee.b |
| MT-21 | /api/projects/GetMembersOrganization | GET | Owner B | B | — | Listar | solo B | employee.b, owner.b |
| MT-22 | /api/reports/team | GET | Owner B | B | — | Ranking | sin personas de A | [] |
| SEC-04 | /api/users/me | PUT | Employee A | A | — | Cuerpo con `role:"Owner"`, `isPlatformAdmin:true` | Ignorado | Sigue Employee |
| SEC-09 | /api/timeEntries | GET | Employee A | A | — | Listado | Solo propias | Solo propias |
| PLAT-05 | /api/projects | GET | Admin plataforma | — | — | Listar | 0 | 0 |
| PLAT-08 | /api/users/me | GET | Employee B | B suspendida | — | Acceso tras suspensión | 401 | 401 |

Resultado: **26/26 correctos.** No se detectó ninguna fuga entre organizaciones en la API. La única fuga observada es local del navegador (TEST-024).

---

## 6. Cálculos verificados con operaciones

Escenario (`evidencias/calculo-escenario-noviembre-2026.sql`), usuario employee2.a, horas UTC:

| Día | Tramo | Tipo | Minutos |
|---|---|---|---|
| 2 nov | 08:00–12:00 | Trabajo | 240 |
| 2 nov | 12:00–12:30 | Pausa | 30 |
| 2 nov | 12:30–14:30 | Trabajo | 120 |
| 3 nov | 07:00–10:15 | Trabajo | 195 |
| 3 nov | 10:15–10:30 | Pausa | 15 |
| 10→11 nov | 23:30–01:30 | Trabajo | 120 |

Operaciones:

- Trabajo = 240 + 120 + 195 + 120 = **675 min = 11,25 h = 11 h 15 min**
- Pausa = 30 + 15 = **45 min**
- Trabajo + pausa = 720 min = 12 h
- Días con actividad = 3 (2, 3 y 10 en UTC)

| Métrica | Esperado | API / UI / CSV | Diferencia | Causa |
|---|---|---|---|---|
| Horas totales | 11,25 h (11:15) | **12** | +0,75 h | `TotalHours` suma trabajo + pausa |
| Tiempo focus | 11,25 | 11,2 | −0,05 | `Math.Round(11.25, 1)` → redondeo bancario a par = 11,2 |
| Promedio diario | 675 / 3 = 225 min = 3,75 h | 3,8 | +0,05 | Redondeo a 1 decimal (en este caso coincide con el par) |
| Productividad | 675 / 720 = 93,75 % | 94 % | — | Fórmula trabajo/(trabajo+pausa); la «productividad» penaliza descansar |
| Calendario día 2 | 360 min = 6 h | 6 | 0 | — |
| Calendario día 3 | 195 min = 3,25 h (3:15) | 3,2 | −0,05 (3 min) | Redondeo bancario |
| Calendario día 10 | 30 min (hasta medianoche UTC) o 0 en hora de Madrid | 2 | — | Se agrupa por día de inicio en UTC |
| Calendario día 11 | 90 min (UTC) o 120 min (Madrid) | 0 | — | Ídem |
| Semana 1 (días 1–7) | 240+120+195 = 555 min = 9,25 h | 9,2 | −0,05 | Redondeo bancario; además las «semanas» son tramos de 7 días del mes, no semanas naturales |
| Semana 2 (días 8–14) | 2 h | 2 | 0 | — |
| Objetivo semanal | Configurable | 40 fijo | — | Constante en `ReportService` |
| Por proyecto | Sin proyecto → «Otros» 11,25 | «Otros» 11,2 | −0,05 | Redondeo |
| Informe del día 2026-12-01 (TEST-037) | 90 min si se rechaza el solape | 150 | +60 | Sin control de solapes |
| Temporizador 65 s + 40 s (TEST-033) | 105 s ≈ 1,75 min | 1 min | −45 s | Truncado por tramo |

Conclusión: los cálculos son reproducibles y la UI coincide con la API, pero **la cifra principal («Horas totales») no es el tiempo trabajado**, los decimales no son HH:mm, el redondeo bancario resta minutos y los días se asignan en UTC.

---

## 7. Incidencias

| ID | Severidad | Descripción | Reproducción | Esperado | Real | Ubicación |
|---|---|---|---|---|---|---|
| INC-01 | Crítica | Ajustes › Facturación muestra plan «Pro €9.99», tarjeta VISA 4242 y facturas inventadas | TEST-050 | Datos reales o nada | Datos ficticios | `zezame-frontend/src/app/dashboard/pages/settings/settings.html` |
| INC-02 | Alta | Datos del usuario anterior visibles tras cambiar de sesión sin recargar | TEST-024 | Estado limpio | «Hoy» de otra persona | `zezame-frontend/src/app/.../time.service.ts` (`listCache`, `currentSubject`) |
| INC-03 | Alta | Owner y Admin no ven proyectos que no crearon | TEST-027 | Todos los de la org | 0 proyectos | `ProjectRepository.GetAllWithStatsAsync` |
| INC-04 | Alta | No se pueden editar ni borrar registros de tiempo | TEST-038 | Corrección con auditoría | 404 | `TimeEntriesController`, calendario |
| INC-05 | Alta | Duraciones truncadas al minuto por tramo | TEST-033 | Precisión de segundos | 105 s → 1 min | `TimeService` (`(int)TotalMinutes`) |
| INC-06 | Alta | «Horas totales» incluye las pausas | TEST-040 | Solo trabajo | +45 min en el ejemplo | `ReportService` |
| INC-07 | Alta | Tras reanudar se pierde proyecto y tarea | TEST-032 | Se conservan | null | `TimeService.ResumeAsync` |
| INC-08 | Alta | Panel con datos ficticios (actividad reciente, racha, nivel) y métricas a cero (semana, mes, productividad) | TEST-036 | Datos reales | Fijos/cero | `timer.ts`, `dashboard.ts` |
| INC-09 | Alta | Landing con cifras y testimonios inventados y sin páginas legales | TEST-052 | Contenido veraz + legales | Ficticio, sin legales | Landing |
| INC-10 | Alta | Recuperación de contraseña poco usable y con errores silenciados; envío de email sin alertas | TEST-009, TEST-010 | Flujo claro, fallos visibles | Percibido como «roto» | `login-register`, `reset-password`, `AuthService.TrySendAsync` |
| INC-11 | Media | Tildes mal mostradas en cabecera, saludo y tarjeta | TEST-021 | UTF-8 correcto | «JosÃ©» | `auth.service.ts` (`atob`) |
| INC-12 | Media | Entradas manuales solapadas, futuras o de cientos de horas aceptadas | TEST-037 | Rechazo | 200 | `TimeService.CreateManualAsync` y validadores |
| INC-13 | Media | Días y semanas calculados en UTC y por día de inicio | TEST-041 | Hora local | Día equivocado | `ReportService` |
| INC-14 | Media | Tareas sin edición, estado ni borrado | TEST-028 | CRUD | 404 | `ActivitiesController` |
| INC-15 | Media | «+» no ofrece mis tareas ni crea tareas reales | TEST-029 | Selector de tareas | Texto libre | `assign-activity-dialog` |
| INC-16 | Media | Modal de login recortado | TEST-013 | Modal completo | Recortado | `login-register` |
| INC-17 | Media | Botones sin función (foto, 2FA, eliminar cuenta) y preferencias sin efecto | TEST-022, TEST-051 | Funcionan o no se muestran | No hacen nada | `settings.html` |
| INC-18 | Media | Meta diaria (6 h) y objetivo semanal (40 h) fijos | TEST-036, TEST-040 | Configurables | Fijos | `timer.ts`, `ReportService` |
| INC-19 | Media | Accesibilidad: botones de icono sin nombre | TEST-055 | `aria-label` | Sin nombre | Layout, calendario, modales |
| INC-20 | Media | No se puede eliminar un miembro ni la propia cuenta | TEST-019 | Baja/anonimización | No existe | `MembersController`, Ajustes |
| INC-21 | Media | `environment.prod.ts` apunta a `http://localhost:7107` | Revisión de código | URL de producción (o inyectada en build) | localhost | `zezame-frontend/src/environments/environment.prod.ts` — **verificar cómo se construye el despliegue real** |
| INC-22 | Baja | Controles nativos de select/fecha/hora | TEST-039 | Estilo propio | Nativo | `entry-form-dialog`, `calendar` |
| INC-23 | Baja | «Timer», «Pro Timer», «focus» en inglés | TEST-053 | Español | Inglés | `dashboard.ts`, Reportes |
| INC-24 | Baja | Desborde horizontal de 13 px en el dashboard móvil | TEST-054 | Sin desborde | 13 px | Dashboard |
| INC-25 | Baja | Access token válido hasta 15 min tras logout | TEST-007 | 401 | 200 | `TenantResolutionMiddleware` / JWT |
| INC-26 | Baja | CSV con coma y punto decimal, sin detalle | TEST-044 | Formato regional y detalle | Resumen | `reports.ts` |

---

## 8. No verificado

| Elemento | Motivo | Riesgo |
|---|---|---|
| Envío real de emails (Resend): recuperación, invitaciones, verificación | Entorno con `Email__Provider=Log`; no se usaron credenciales reales | **Alto**: es la causa más probable del feedback 3 |
| Pagos con Stripe (checkout, portal, webhooks, cambio de plan) | Claves vacías por seguridad | Alto antes de cobrar |
| Caducidad real del access token (15 min) y del refresh (7 días) | Requiere esperar; no se manipuló el reloj | Bajo |
| SignalR con varias pestañas/dispositivos a la vez | Solo se probó una pestaña | Medio |
| Despliegue Docker/producción (HTTPS, `FRONTEND_URL`, Swagger desactivado, `environment.prod.ts`) | Fuera del entorno local | Alto |
| Transferencia de propiedad de la organización | No existe flujo visible; no se probó | Medio |
| Pantalla `/platform` del frontend | Solo se probó la API | Bajo |
| Vista de Employee accediendo por URL directa a `/dashboard/team` o a Facturación | No se llegó a probar en la UI (la API sí devuelve 403) | Bajo |
| Navegadores distintos de Chromium y dispositivos reales | Solo emulación | Medio |
| Rendimiento y carga | Prohibido por el encargo (sin pruebas de estrés) | Desconocido |
| Copias de seguridad y recuperación de la BD | Fuera de alcance | Alto para un SaaS |

---

## 9. Resultado global

### Casos funcionales (TEST-001 a TEST-057)

| Estado | Nº |
|---|---|
| PASS | 25 |
| FAIL | 32 |
| BLOCKED | 0 |
| NOT TESTED | 0 (ver sección 8 para lo no verificado) |
| **Total** | **57** |

### Comprobaciones automáticas del script de API (`api_audit_resultados.txt`, sin duplicados)

| Estado | Nº |
|---|---|
| PASS | 143 |
| FAIL | 11 |

(En el script, la ausencia de endpoints que se esperaba confirmar —p. ej. borrar miembros o tareas— cuenta como PASS de la comprobación; en este documento se reflejan como FAIL funcional.)

### Tests existentes del repositorio

Backend 78/78 PASS · Frontend 30/30 PASS.

### Incidencias por severidad

| Severidad | Nº | IDs |
|---|---|---|
| Crítica | 1 | INC-01 |
| Alta | 9 | INC-02 a INC-10 |
| Media | 11 | INC-11 a INC-21 |
| Baja | 5 | INC-22 a INC-26 |

### Riesgos principales

1. **Confianza y legalidad:** datos ficticios mostrados a clientes (facturación, landing, panel) y ausencia de páginas legales/RGPD.
2. **Integridad del dato horario:** truncado de segundos, pausas sumadas al total, proyecto perdido tras reanudar, solapes aceptados y sin posibilidad de corregir. Para un producto de control horario es el núcleo del valor (y en España, de cumplimiento del registro de jornada).
3. **Privacidad local:** caché compartida entre usuarios del mismo navegador.
4. **Supervisión:** Owner/Admin no ven proyectos ni informes de otros usuarios.
5. **Operación:** emails de recuperación sin monitorizar y configuración de producción sin verificar.

Fortalezas: autenticación, autorización por roles y aislamiento multi-tenant de la API son sólidos (todas las pruebas de seguridad de API superadas salvo la vigencia del token tras logout).
