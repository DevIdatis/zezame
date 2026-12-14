# Guía de verificación de Zezame

Cómo comprobar por tu cuenta que Zezame funciona, con las mismas pruebas que se hicieron al
desarrollar las mejoras del roadmap comercial (`docs/QA/ROADMAP_MEJORAS_COMERCIALES.md`, BL-01 a BL-39).

Tiene tres partes:

1. **Preparar un entorno local de pruebas** con datos realistas (§1 y §2).
2. **Lanzar las pruebas automáticas**: cuatro baterías, unos 10 minutos en total (§3).
3. **Comprobar a mano, punto por punto**, lo que cada mejora cambió, con lo que tienes que hacer y lo
   que tienes que ver (§4), más comprobaciones generales de seguridad, roles y accesibilidad (§5).

Cada punto indica también qué prueba automática lo vigila, para que sepas qué está cubierto aunque
no lo mires a mano. La auditoría original (`AUDITORIA_FUNCIONAL_Y_PLAN_DE_PRUEBAS.md`) describe el
problema de partida de cada punto (columna «Origen» del roadmap: `TEST-…`, `INC-…`).

> **Nunca contra producción ni contra tu base de desarrollo.** Todo lo de esta guía crea
> organizaciones y usuarios con emails fijos. Usa la base de datos de usar y tirar del §1.

---

## 1. Preparar el entorno

Requisitos: Docker, .NET 8, Node 22 y Python 3.10 o posterior. Todos los comandos son de PowerShell
y se lanzan **desde la raíz del repositorio**.

### 1.1 Base de datos de pruebas

Un PostgreSQL aparte (puerto 5435), que no toca tu base de desarrollo:

```powershell
docker run -d --name zezame-guia-db -e POSTGRES_USER=zezame -e POSTGRES_DB=zezame_guia -e POSTGRES_HOST_AUTH_METHOD=trust -p 127.0.0.1:5435:5432 postgres:18
```

### 1.2 API (terminal 1)

Abre una terminal para la API y déjala abierta. La contraseña de prueba es una que inventes para
estas cuentas (mínimo 12 caracteres, con mayúscula, minúscula y número); no uses una real.

```powershell
$env:ConnectionStrings__Default = "Host=127.0.0.1;Port=5435;Database=zezame_guia;Username=zezame"
$env:Email__Provider = "Log"
$env:RateLimiting__AuthPermitLimit = "200"
$env:RateLimiting__ApiPermitLimit = "5000"
$env:ZEZAME_PLATFORM_ADMIN_PASSWORD = "<contraseña de prueba>"
dotnet run --project zezame-backend/Zezame.Migrator
dotnet run --project zezame-backend/Zezame.Migrator -- create-platform-admin --email plataforma.demo@zezame.test --name "Paula Plataforma"
dotnet run --project zezame-backend/Zezame.Api --launch-profile https *> api.log
```

- `Email__Provider=Log`: los emails no se envían; se escriben en `api.log` con su enlace. Para
  abrir un enlace (verificación, recuperación de contraseña, invitación), búscalo así:

  ```powershell
  Select-String -Path api.log -Pattern "reset-password\?token=\S+" | Select-Object -Last 1
  ```

  Cambia `reset-password` por `verify-email` o `accept-invitation` según el caso.
- Los límites de peticiones se suben para que el script de datos y las pruebas no choquen con ellos.
  Para probar el límite real (§5.1), arranca la API sin esas dos variables.
- La API usa el certificado de desarrollo de .NET. Si el navegador avisa de que la conexión no es
  segura, ejecuta una vez `dotnet dev-certs https --trust`.
- `api.log` lo ignora git (`*.log` en `.gitignore`); no lo compartas: contiene enlaces con tokens.

Comprueba que responde: <https://localhost:7107/health/live> debe decir `Healthy`.

### 1.3 Frontend (terminal 2)

```powershell
cd zezame-frontend
npm ci
npm start
```

La app queda en <http://localhost:4200> y habla con la API de `https://localhost:7107`.

### 1.4 Datos de prueba (terminal 3)

```powershell
$env:QA_PASSWORD = "<la misma contraseña de prueba>"
$env:QA_API_LOG = "api.log"
$env:QA_DB_CONTAINER = "zezame-guia-db"
python -I docs/QA/scripts/seed_demo.py
```

Crea por la API, como lo haría una persona (con invitaciones de verdad), todo lo del §2. Con
`QA_DB_CONTAINER` carga además el **escenario de cálculo de la auditoría** (noviembre de 2026, con
resultado conocido), que necesita pausas y por eso se inserta directamente en la base.

El script solo funciona una vez por base de datos (los emails son fijos). Para empezar de cero, ve
al §6 y vuelve a montar el entorno.

---

## 2. Cuentas y datos de prueba

Todas las cuentas usan la contraseña de prueba y acaban en `@zezame.test`.

| Organización | Email | Rol | Nombre | Para qué sirve |
|---|---|---|---|---|
| Núñez Güell Asesores (A) | `jose.demo` | Propietario | José Núñez Güell | Dirección: ve todo, aprueba correcciones |
| | `ana.demo` | Administradora | Ana Administradora | Gestión de personas |
| | `inigo.demo` | Responsable | Íñigo Ramírez | Responsable del proyecto «Web corporativa — Ñandú» |
| | `lucia.demo` | Empleada | Lucía Peñalver | Registros de los últimos 5 días laborables, 1 corrección pendiente, cumpleaños en 2 días |
| | `francois.demo` | Empleado | François Çelik Müller | Escenario de cálculo de noviembre de 2026 |
| Beta Logística (B) | `bruno.demo` | Propietario | Bruno Beta | Otra organización: no debe ver nada de A |
| | `berta.demo` | Empleada | Berta Beta | |
| | `marta.demo` | Responsable | Marta Consultora | También es Propietaria de **Gestoría Ñandú** (BL-37) |
| | `pendiente.demo` | — | — | Invitación pendiente en B |
| Plataforma | `plataforma.demo` | Administradora de la plataforma | Paula Plataforma | Panel `/platform` |

Datos que hay en A:

- **Proyectos:** «Web corporativa — Ñandú» (del Responsable, con Lucía y François) y «Campaña de
  Navidad» (del Propietario).
- **Tareas** en «Web corporativa»: «Diseño de portada» (Lucía, estimada en 10 h), «Textos y
  traducciones» (François) y «Revisión final» (sin asignar).
- **Registros:** Lucía e Íñigo, los 5 días laborables anteriores a hoy; José, uno el último día.
- **Aprobar correcciones** activado, con una entrada manual de Lucía pendiente («Reunión con la imprenta»).
- **Plazas:** A está llena (plan Gratis, 5 plazas).

**Escenario de cálculo** (François, noviembre de 2026, horas UTC; ver §6 de la auditoría):

| Día | Tramo | Tipo |
|---|---|---|
| 2 nov | 08:00–12:00, 12:30–14:30 | Trabajo (6 h) |
| 2 nov | 12:00–12:30 | Pausa |
| 3 nov | 07:00–10:15 | Trabajo |
| 3 nov | 10:15–10:30 | Pausa |
| 10→11 nov | 23:30–01:30 | Trabajo (cruza la medianoche) |

Resultado correcto: **trabajo 11:15**, pausas 0:45, **3 días** trabajados, media 3:45 por día.

---

## 3. Pruebas automáticas

Lo mismo que ejecuta el CI (`.github/workflows/ci.yml`). Si alguna falla, el número de pruebas y el
nombre de la que falla salen al final de cada comando.

| Batería | Comando | Necesita | Resultado esperado |
|---|---|---|---|
| Backend (xUnit + Testcontainers) | `dotnet test zezame-backend/Zezame.Tests` | Docker | 185 correctas |
| Frontend (Karma, orden aleatorio) | `cd zezame-frontend; npx ng test --watch=false --browsers=ChromeHeadless` | Chrome | 187 correctas |
| E2E (Playwright) | `cd e2e; npm ci; npx playwright install chromium; npx playwright test` | API del §1.2 en marcha | 8 correctas |
| Auditoría de la API | ver `e2e/README.md`, paso 3 | Una base **vacía** (no la de esta guía) | 155 PASS, 0 FAIL |

Notas:

- **Backend:** levanta su propio PostgreSQL en Docker; no usa la base del §1.
- **Frontend:** el orden es aleatorio a propósito. Si una prueba falla solo a veces, repítela: es un
  fallo real de aislamiento entre pruebas.
- **E2E:** reutiliza la API que tengas en marcha (por eso necesita los límites del §1.2) y arranca
  el frontend si no lo está.
- **Auditoría:** usa cuentas fijas distintas (`owner.a@zezame.test`…) y espera una base recién
  creada: monta otra con otro nombre y puerto, o repite el §1 sin el paso 1.4.
- El **escenario de cálculo** también está automatizado (`CalculationScenarioTests.cs`) y corre con
  el backend.

---

## 4. Comprobaciones manuales por punto del roadmap

Cómo leer cada punto:

- **Antes:** el problema que encontró la auditoría.
- **Comprueba:** los pasos, con las cuentas del §2.
- **Debes ver:** el resultado correcto. Si ves otra cosa, es un fallo.
- **Automatizado en:** las pruebas que ya lo vigilan.

Marca cada casilla al terminar. Para entrar con una cuenta: <http://localhost:4200> → **Iniciar
sesión**. Para cambiar de cuenta, **Cerrar sesión** en la barra lateral (o usa una ventana de
incógnito para tener dos personas a la vez).

> El aviso de cookies («Entendido») solo informa de cookies técnicas; puedes cerrarlo.

### P0 · Bloqueaban la venta

#### BL-01 · Sin facturación inventada en Ajustes
- **Antes:** Ajustes › Facturación mostraba un plan «Pro €9.99», una tarjeta VISA 4242 y facturas inventadas.
- **Comprueba:** entra como `jose.demo` → **Ajustes** → pestaña **Facturación**.
- **Debes ver:** el plan real (Gratis, 5 plazas) y un enlace a la página **Facturación**. Ninguna tarjeta ni factura de ejemplo.
- **Automatizado en:** `settings.spec.ts`, `dead-controls.spec.ts`.
- [x] Hecho

#### BL-02 · Sin datos ficticios en el panel
- **Antes:** el panel mostraba actividad reciente, racha y nivel inventados.
- **Comprueba:** entra como `berta.demo` (sin registros) y mira el **Temporizador**.
- **Debes ver:** ceros y textos de «aún no hay» donde no hay datos. Ninguna racha, nivel ni actividad que no exista.
- **Automatizado en:** `timer.spec.ts`, `panel-data.spec.ts`.
- [x] Hecho

#### BL-03 · Landing veraz, páginas legales y cookies
- **Antes:** cifras y testimonios inventados y sin páginas legales.
- **Comprueba:** abre <http://localhost:4200/main> sin sesión. Recorre **Características**, **Cómo funciona** y **Precios**, y el pie con los enlaces legales.
- **Debes ver:**
  - ninguna cifra de clientes ni testimonios;
  - la vista del panel marcada como «Vista de ejemplo con datos ficticios»;
  - los precios son los planes reales de la API (Gratis y los de pago);
  - **Aviso legal**, **Privacidad**, **Términos** y **Cookies** abren su página (`/legal/...`);
  - el aviso de cookies dice que solo hay cookies técnicas y no pide aceptar nada más.
- **Automatizado en:** `hero-section`, `feature-section`, `pricing-section` y `cookie-notice` specs. Las páginas legales, solo a mano.
- [x] Hecho

#### BL-04 · Nada de la persona anterior al cambiar de sesión
- **Antes:** tras cerrar sesión y entrar con otra cuenta sin recargar, se veía el «Hoy» de la anterior.
- **Comprueba:** entra como `lucia.demo`, mira el temporizador y el calendario. **Cerrar sesión** y, sin recargar, entra como `bruno.demo`.
- **Debes ver:** el panel de Bruno vacío. Nada de Lucía (ni horas, ni proyectos, ni nombre).
- **Automatizado en:** `auth.service.spec.ts`, specs de servicios con caché.
- [x] Hecho

#### BL-05 · Tildes bien escritas
- **Antes:** «JosÃ©» en la cabecera, el saludo y la tarjeta.
- **Comprueba:** entra como `jose.demo` y luego como `francois.demo`.
- **Debes ver:** «¡Hola, José!», «José Núñez Güell», «François Çelik Müller» y «Núñez Güell Asesores» bien escritos en la barra lateral, el saludo y Equipo.
- **Automatizado en:** `auth.service.spec.ts` (`decodeJwtPayload`), auditoría `API-ENC-*`.
- [x] Hecho

#### BL-06 · Recuperación de contraseña fiable
- **Antes:** flujo confuso y errores de envío silenciados.
- **Comprueba:**
  1. Sin sesión: **Iniciar sesión** → **¿Has olvidado tu contraseña?** → escribe `berta.demo@zezame.test` → envía.
  2. Prueba también con un email que no existe.
  3. Busca el enlace `reset-password` en `api.log` (§1.2) y ábrelo.
  4. Escribe una contraseña nueva (el formulario muestra los requisitos en vivo) y entra con ella.
- **Debes ver:**
  - el mismo mensaje neutro para el email existente y el inexistente (no revela quién tiene cuenta);
  - el enlace sirve una sola vez: al abrirlo otra vez, «Enlace no válido»;
  - con la contraseña nueva entras; con la antigua, no.
- **Automatizado en:** `SecurityTests.cs`, auditoría `API-AUTH-*`.
- [x] Hecho

#### BL-07 · Las pausas no cuentan como horas trabajadas
- **Antes:** «Horas totales» sumaba trabajo y pausa (12 h en el escenario en vez de 11:15) y la «productividad» penalizaba descansar.
- **Comprueba:** entra como `francois.demo` → **Reportes** → ve a **noviembre de 2026** con las flechas del mes.
- **Debes ver:** horas trabajadas **11:15**. Las pausas, aparte (0:45), y ningún indicador que baje por hacer pausas.
- **Automatizado en:** `CalculationScenarioTests.cs`, E2E `reports.spec.ts`.
- [x] Hecho

#### BL-08 · Duraciones exactas (segundos) y formato horas:minutos
- **Antes:** cada tramo se truncaba al minuto (65 s + 40 s = 1 min) y las horas salían en decimales (11,2).
- **Comprueba:**
  1. Como `berta.demo`, pulsa **Empezar** y **Detener** a los ~40 s. Repite otra vez.
  2. Mira el resumen del día y el calendario de hoy.
  3. Como `francois.demo`, en **Calendario › noviembre 2026**, mira el día 3.
- **Debes ver:**
  - el día suma los dos tramos (~80 s → 0:01); antes daba 0:00;
  - el día 3 de noviembre muestra **3:15** (no 3,2);
  - todas las duraciones en formato h:mm.
- **Automatizado en:** `CalculationScenarioTests.cs`, `TimeAndReportTests.cs`.
- [x] Hecho

#### BL-09 · Reanudar conserva proyecto y tarea
- **Antes:** tras pausar y reanudar, el tiempo se quedaba sin proyecto ni tarea.
- **Comprueba:** como `lucia.demo`: **Elegir tarea o proyecto** → «Diseño de portada» → **Asociar al tiempo** → **Empezar** → **Pausar** → **Reanudar** → **Detener**.
- **Debes ver:** en **Calendario › hoy**, los tramos de trabajo antes y después de la pausa con el proyecto «Web corporativa — Ñandú» y la tarea.
- **Automatizado en:** `TimeAndReportTests.cs`, E2E `timer.spec.ts`.
- [x] Hecho

#### BL-10 · Propietario y Admin ven todos los proyectos
- **Antes:** el Propietario veía 0 proyectos si no los había creado él.
- **Comprueba:** entra como `jose.demo` y luego como `ana.demo` → **Proyectos**.
- **Debes ver:** los dos proyectos, también «Web corporativa — Ñandú», creado por Íñigo. Como `lucia.demo`, solo los proyectos donde participa.
- **Automatizado en:** `MemberAndAuthorizationTests.cs`, auditoría `API-PROJ-*`.
- [x] Hecho

#### BL-11 · Corregir y borrar registros, con historial y validación
- **Antes:** no se podían editar ni borrar registros, y se aceptaban entradas solapadas, futuras o de cientos de horas.
- **Comprueba** como `ana.demo` (corrige al momento):
  1. **Calendario** → un día con registros → pulsa una entrada → **Corregir entrada**. Cambia la hora de fin, escribe un motivo y guarda.
  2. Vuelve a abrirla → **Ver historial**.
  3. **Añadir Entrada** solapada con otra del mismo día; otra con fecha de mañana; otra de más de 24 h; otra con fin antes que inicio.
  4. Abre una entrada → **Borrar** → **Confirmar borrado**.
- **Debes ver:**
  - el cambio aplicado y, en el historial, quién, cuándo, el valor anterior, el nuevo y el motivo;
  - sin motivo (mínimo 3 caracteres) no deja guardar la corrección;
  - mensajes claros: «Ese intervalo se solapa con otro registro…», «No se pueden registrar horas en el futuro», «La hora de fin debe ser posterior al inicio» y el máximo de 24 h;
  - con el temporizador en marcha, su registro no se puede editar ni borrar.
- **Automatizado en:** `TimeEntryEditAndRangeReportTests.cs`, `entry-form-dialog` specs.
- [x] Hecho

#### BL-12 · Informes por persona y rango de fechas
- **Antes:** no había informes de equipo.
- **Comprueba:**
  1. Como `inigo.demo`: **Reportes** → **Informe por persona y fechas** → en la persona elige «Lucía Peñalver» → periodo **Semana pasada** o **Esta semana**.
  2. Como `lucia.demo`, abre el mismo informe.
- **Debes ver:**
  - Íñigo ve a las personas de sus proyectos; José y Ana, a toda la organización;
  - Lucía solo puede elegir «Yo»;
  - el informe trae horas trabajadas, media por día trabajado, días trabajados, detalle por día, por proyecto y la lista de registros.
- **Automatizado en:** `TimeEntryEditAndRangeReportTests.cs`, E2E `reports.spec.ts`.
- [x] Hecho

### P1 · Necesario para una venta sostenible

#### BL-13 · Días en la zona horaria de cada persona
- **Antes:** los días se calculaban en UTC; un registro de 23:30 a 01:30 caía en el día equivocado.
- **Comprueba:** como `francois.demo`: **Ajustes › Perfil › Zona horaria** → «Europe/Madrid» → guardar. Ve a **Calendario › noviembre 2026**, días 10 y 11. Cambia la zona a «Atlantic/Reykjavik» (UTC todo el año; el selector no ofrece «UTC» tal cual) y vuelve a mirar.
- **Debes ver:** con Madrid (UTC+1 en noviembre), el tramo de 23:30–01:30 UTC es 00:30–02:30 del día 11, así que el día 10 queda vacío y el **11 suma 2:00**. Con Reykjavik (UTC), el día 10 suma 0:30 y el 11, 1:30. El total del mes no cambia (11:15).
- **Automatizado en:** `TimeZoneReportTests.cs`, `time-zone.interceptor.spec.ts`.
- [x] Hecho

#### BL-14 · Periodos rápidos
- **Comprueba:** en **Informe por persona y fechas**, prueba **Hoy**, **Esta semana**, **Semana pasada**, **Este mes**, **Mes pasado**, **Este trimestre**, **Este año** y **Personalizado**.
- **Debes ver:** las fechas de inicio y fin cambian según el periodo (semanas de lunes a domingo) y el informe se recalcula.
- **Automatizado en:** `time-report.spec.ts`.
- [x] Hecho

#### BL-15 · Exportación a Excel
- **Antes:** solo había un CSV con decimales.
- **Comprueba:** en el informe de Lucía (semana pasada) → **Exportar Excel**. Abre el fichero.
- **Debes ver:** horas en formato h:mm, una hoja de resumen y el detalle de registros. Una descripción que empiece por `=` se ve como texto, no como fórmula.
- **Automatizado en:** `RangeExportTests.cs`, E2E `reports.spec.ts`.
- [x] Hecho

#### BL-16 · Exportación a PDF (registro de jornada)
- **Comprueba:** en el mismo informe → **PDF**.
- **Debes ver:** un PDF con la empresa, la persona, el periodo, los registros por día y los totales, apto como registro de jornada. Tildes bien escritas.
- **Automatizado en:** `RangePdfExportTests.cs`.
- [x] Hecho

#### BL-17 · Jornada y objetivos configurables
- **Antes:** meta de 6 h al día y 40 h a la semana fijas.
- **Comprueba:**
  1. Como `jose.demo`: **Ajustes › Jornada › Jornada de la organización** → cambia el viernes a 6 h → **Guardar jornada**.
  2. Como `ana.demo`: **Equipo** → Lucía → **Jornada** → ponle una jornada propia.
  3. Entra como `lucia.demo` y mira el temporizador y el informe.
- **Debes ver:** la meta del día y el objetivo del informe siguen la jornada (la propia si la tiene, si no la de la organización), con el saldo de horas (de más o de menos).
- **Automatizado en:** `WorkWeekTests.cs`, `work-week-editor` specs.
- [x] Hecho

#### BL-18 · Formularios de contraseña
- **Comprueba:** en el registro (**Empezar gratis**), en **Ajustes › Seguridad** (cambiar contraseña), en restablecer contraseña y al aceptar una invitación nueva.
- **Debes ver:** botón del ojo para mostrar u ocultar, requisitos que se marcan mientras escribes y campo «Repite la contraseña» que avisa si no coincide.
- **Automatizado en:** `password-input` specs, `login-register.spec.ts`.
- [x] Hecho

#### BL-19 · El «+» del temporizador ofrece tus tareas y crea tareas reales
- **Antes:** el «+» solo pedía texto libre.
- **Comprueba:**
  1. Como `lucia.demo` → **Elegir tarea o proyecto**: arriba salen sus tareas asignadas. Crea una tarea nueva en «Web corporativa» desde ese diálogo → **Crear tarea**.
  2. Como `lucia.demo` → **Proyectos** → «Web corporativa» → **Tareas** → **Nueva tarea**.
- **Debes ver:**
  - «Diseño de portada» entre sus tareas;
  - la tarea nueva aparece en **Proyectos › Tareas** de ese proyecto, asignada a Lucía;
  - en el formulario de **Nueva tarea** pone «Se asignará a ti.», sin elegir persona: una empleada crea tareas solo para sí. Asignarlas a otra persona sigue siendo cosa de quien gestiona el proyecto.
- **Automatizado en:** `assign-activity-dialog` specs, `ActivityLifecycleTests.cs`.
- [ ] Hecho
- **Resultado:** No aparece el botón para crear la tarea en la moodal, soloo se pueden crear "notas"
- **Corregido:** la API solo dejaba crear tareas a partir de Manager. Ahora cualquier miembro del proyecto crea las suyas. Vuelve a comprobarlo.

#### BL-20 · Tareas: crear, editar y cambiar de estado
- **Comprueba:** como `inigo.demo`: **Proyectos** → «Web corporativa» → **Tareas** → **Nueva tarea**; edita una; cambia «Revisión final» a completada y otra a cancelada; **Ocultar canceladas**.
- **Debes ver:** el contador «completadas/total» y la barra de progreso del proyecto cambian. Lucía (empleada) puede cambiar el estado de sus tareas, pero no borrar las de otros.
- **Automatizado en:** `ActivityLifecycleTests.cs`, `project-tasks-dialog` specs.
- [x] Hecho

#### BL-21 · Modal de login completo y nombres accesibles
- **Antes:** el modal salía recortado y los botones de icono no tenían nombre.
- **Comprueba:** abre **Iniciar sesión** con la ventana baja (o a 375 px de ancho). Recorre la app solo con el teclado (Tab, Mayús+Tab, Enter, Escape) y, si puedes, con un lector de pantalla (NVDA o Narrador).
- **Debes ver:** el modal se desplaza y se ve entero; Escape lo cierra. Los botones de icono (campana, flechas del mes, menú, empezar/pausar…) se anuncian con su nombre.
- **Automatizado en:** `a11y-names.spec.ts`, `login-register.spec.ts`.
- [x] Hecho

#### BL-22 · Configuración de producción y monitorización
- **Comprueba:**
  - <https://localhost:7107/health/live> y <https://localhost:7107/health/ready>.
  - Lee `docs/OPERACIONES.md` §1: lista de comprobación antes de abrir al público.
- **Debes ver:** `Healthy` en las dos. En producción, la API no arranca si falta configuración obligatoria (lo explica `OPERACIONES.md`).
- **Automatizado en:** `MonitoringTests.cs`.
- [x] Hecho

#### BL-23 · Bajas (RGPD) y exportación de datos
- **Comprueba:**
  1. Como `berta.demo`: **Ajustes › Seguridad** → **Descargar mis datos** → **Descargar**. Abre el fichero.
  2. Como `bruno.demo`: **Equipo** → Berta → **Dar de baja**. Lee el diálogo y confirma.
  3. Intenta entrar como `berta.demo`.
- **Debes ver:**
  - el fichero con sus datos personales y registros;
  - el diálogo explica que su registro horario se conserva 4 años (obligación legal) y lo demás se borra;
  - Berta ya no puede entrar y su email queda libre (se puede volver a invitar);
  - en el informe de B, sus registros siguen con su nombre.
- **Automatizado en:** `AccountRemovalTests.cs`, `account-removal.spec.ts`.
- [x] Hecho

#### BL-24 · Ningún botón sin función
- **Comprueba:** recorre **Ajustes** (todas las pestañas), **Equipo** y el panel.
- **Debes ver:** todo botón visible hace algo. No hay «próximamente» ni botones muertos.
- **Automatizado en:** `dead-controls.spec.ts`.
- [x] Hecho

#### BL-25 · Pruebas E2E y auditoría en CI
- **Comprueba:** el §3 de esta guía; en GitHub, la pestaña **Actions** de un PR.
- **Debes ver:** el trabajo `e2e` con la auditoría de la API y Playwright en verde.
- [x] Hecho

### P2 · Diferenciación

#### BL-26 · Textos en español
- **Comprueba:** recorre todas las páginas y provoca algún error (contraseña mal, formulario vacío).
- **Debes ver:** todo en español, también los mensajes de error de la API. Nada de «Timer», «focus» ni «Pro Timer».
- **Automatizado en:** `spanish-texts.spec.ts`, `SpanishMessagesTests.cs`.
- [x] Hecho

#### BL-27 · Desplegables y selectores de fecha y hora propios
- **Comprueba:** **Calendario › Añadir Entrada**: abre el selector de fecha, el de hora y el de proyecto, primero con el ratón y luego solo con el teclado (flechas, Enter, Escape).
- **Debes ver:** controles con el estilo de la app (no los del navegador), usables con teclado; **Hoy** y **Borrar** en el calendario.
- **Automatizado en:** `form-controls` specs.
- [x] Hecho

#### BL-28 · Panel con semana, mes y actividad reciente reales
- **Comprueba:** como `lucia.demo` → **Temporizador**: tarjetas Hoy, Esta semana, Este mes y Pausas hoy; **Actividad Reciente**; botón **Continuar** de una actividad.
- **Debes ver:** cifras que cuadran con el calendario. **Continuar** arranca el temporizador con ese proyecto y tarea (desactivado si ya hay uno en marcha).
- **Automatizado en:** `panel-data.spec.ts`, `timer.spec.ts`.
- [x] Hecho

#### BL-29 · Estado del equipo en tiempo real
- **Comprueba:** abre dos ventanas: `ana.demo` en **Equipo** (bloque **Ahora mismo**) y, en incógnito, `lucia.demo` en el temporizador. Lucía pulsa **Empezar**, luego **Pausar** y **Detener**.
- **Debes ver:** en la ventana de Ana, Lucía pasa a «Trabajando», «En pausa» y sin fichar, sin recargar. Un empleado no ve este bloque.
- **Automatizado en:** `TeamStatusTests.cs`, `team-now` specs.
- [x] Hecho

#### BL-30 · Aprobación de correcciones
- **Comprueba:**
  1. Como `jose.demo`: **Equipo** → pestaña **Correcciones (1)** → la de Lucía muestra el motivo.
  2. **Rechazar** (pide motivo) o **Aprobar**.
  3. Como `lucia.demo`: añade otra entrada manual en el calendario → queda pendiente; **Cancelar solicitud**.
  4. Como `inigo.demo`, intenta aprobar una corrección propia.
- **Debes ver:**
  - el informe no cambia hasta que se aprueba;
  - Lucía recibe el aviso en la campana;
  - nadie aprueba lo suyo («No puedes aprobar ni rechazar tus propias correcciones»);
  - el ajuste está en **Ajustes › Jornada › Aprobar correcciones** (solo Propietario y Admin).
- **Automatizado en:** `CorrectionApprovalTests.cs`, `team-corrections` specs.
- [x] Hecho

#### BL-31 · Aviso de temporizador olvidado
- **Comprueba:** para no esperar 10 h, para la API (Ctrl+C) y vuelve a arrancarla con
  `$env:Reminders__ForgottenTimerHours = "0.02"` (≈ 1 minuto) además de las variables del §1.2.
  Como `berta.demo`, pulsa **Empezar** y espera (la comprobación corre cada 10 minutos).
- **Debes ver:** aviso en la campana, email en `api.log` y, en el temporizador, «¿Se te olvidó el temporizador?» con **Sigo trabajando** y **Detener ahora**. Un solo aviso por registro.
- **Automatizado en:** `ForgottenTimerTests.cs`.
- [x] Hecho

#### BL-32 · Verificación en dos pasos
- **Comprueba:**
  1. Como `berta.demo` (o cualquier cuenta): **Ajustes › Seguridad** → **Activar** → escribe la contraseña.
  2. Añade la **clave manual** a una app de autenticación (Google Authenticator, Microsoft Authenticator, 1Password…) o, sin móvil, ejecuta `python -I docs/QA/scripts/totp.py` y pégala.
  3. Escribe el código → guarda los **códigos de recuperación** (**Copiar** o **Descargar**).
  4. Cierra sesión y entra: tras la contraseña pide el código.
  5. Prueba un código de recuperación (**No tengo el móvil: usar un código de recuperación**) y vuelve a usar el mismo.
  6. Como Propietario/Admin: **Equipo** → esa persona → **Quitar 2 pasos**.
- **Debes ver:**
  - sin el código no hay sesión; 5 códigos erróneos bloquean un rato;
  - cada código de recuperación sirve una vez;
  - un código ya usado no vuelve a valer;
  - **Desactivar** y **Nuevos códigos** piden la contraseña.
- **Nota:** no hay código QR (decisión pendiente); se usa la clave manual.
- **Automatizado en:** `TwoFactorTests.cs`, `two-factor-settings` specs.
- [ ] Hecho

#### BL-33 · Sin desborde horizontal en el móvil
- **Comprueba:** en Chrome, F12 → modo dispositivo → 320 px y 375 px. Recorre el panel, Equipo, Informes y Ajustes. En la consola:
  `document.documentElement.scrollWidth <= window.innerWidth`
- **Debes ver:** `true` en todas las páginas; nada se sale por la derecha.
- **Automatizado en:** revisión manual (no hay prueba automática de maquetación).
- [x] Hecho

### P3 · Pulido

#### BL-34 · Foto de perfil
- **Comprueba:** **Ajustes › Perfil** → **Subir foto** con una imagen JPG, PNG o WebP. Prueba también un PDF y una imagen de más de 2 MB. Luego **Quitar foto**.
- **Debes ver:**
  - la foto recortada en cuadrado en la barra lateral y en Equipo;
  - errores claros con el PDF («La imagen debe ser JPG, PNG o WebP») y con la grande («La imagen ocupa más de 2 MB»);
  - sin foto, las iniciales;
  - en F12 › Red, ninguna petición a servicios externos de avatares.
- **Automatizado en:** `AvatarTests.cs`, `avatar-image.spec.ts`.
- [x] Hecho

#### BL-35 · Avisos por email configurables
- **Comprueba:** **Ajustes › Notificaciones**: activa o desactiva **Temporizador olvidado**, **Correcciones de tiempo**, **Tareas y proyectos** y **Equipo**. Provoca un aviso (por ejemplo, asígnale una tarea desde la cuenta de Íñigo) y mira `api.log`.
- **Debes ver:** con la categoría activada, email en `api.log` además de la campana; desactivada, solo la campana. Los de seguridad (contraseña, dos pasos) se envían siempre.
- **Automatizado en:** `NotificationPreferencesTests.cs`, `notification-settings` specs.
- [ ] Hecho

#### BL-36 · Cerrar sesión surte efecto al momento
- **Antes:** el token de acceso seguía valiendo hasta 15 minutos después de cerrar sesión.
- **Comprueba:** entra como `ana.demo` en una ventana normal y en otra de incógnito. En la normal: **Ajustes › Seguridad** → **Cerrar las demás sesiones**. Usa la de incógnito (cambia de página).
- **Debes ver:**
  - la de incógnito pide volver a entrar al momento; la normal sigue dentro;
  - igual al cambiar la contraseña;
  - **Cerrar sesión** en un dispositivo no cierra los demás.
- **Automatizado en:** `SessionRevocationTests.cs`, auditoría `API-AUTH-19/20`.
- [X] Hecho

### P4 · Validar demanda

#### BL-37 · Mismo email en varias organizaciones
- **Comprueba:**
  1. Entra como `marta.demo`: pregunta **¿En qué organización entras?** con «Beta Logística» (Responsable) y «Gestoría Ñandú» (Propietario). Elige una.
  2. En la barra superior, pulsa el nombre de la organización → **Cambiar a …** la otra.
  3. En el móvil (375 px), abre el menú: «Organización: …» y el cambio.
  4. Como `jose.demo`, invita a `bruno.demo@zezame.test`: A está llena, así que da el error de plazas. Libera una (desactiva a alguien) y vuelve a invitar. Busca el enlace en `api.log` y ábrelo sin sesión.
  5. Como `jose.demo`, invita a `lucia.demo@zezame.test` (ya es miembro).
- **Debes ver:**
  - sin volver a escribir la contraseña, la app se recarga en la otra organización, con su rol y sus datos (nada de la anterior);
  - la página de la invitación de Bruno pide **Tu contraseña de Zezame** (sin nombre ni repetir) y el botón «Unirme a Núñez Güell Asesores»; con otra contraseña, «La contraseña no coincide…»;
  - invitar a Lucía da «Esa persona ya es miembro de tu organización»;
  - si una de las cuentas tiene dos pasos, el cambio pide su código.
- **Automatizado en:** `MultiOrganizationTests.cs`, `organization-switcher.spec.ts`, E2E `organizations.spec.ts`, auditoría `API-ORG-*`.
- [ ] Hecho
- **Resultado:** El cambio lo hace, pero el problema existe a la hora de recargar la página, te lo he puesto en los comentarios

#### BL-38 · Cumpleaños
- **Comprueba:** como `jose.demo`, mira **Cumpleaños esta semana** en el temporizador. Como `lucia.demo`: **Ajustes › Perfil** (campo **Cumpleaños**, junto a la zona horaria) → **Quitar mi cumpleaños**. Intenta guardar una fecha sin marcar el consentimiento.
- **Debes ver:**
  - Lucía en el bloque de cumpleaños (en 2 días); después de quitarlo, ya no sale;
  - sin consentimiento no deja guardar;
  - Bruno (otra organización) no lo ve nunca;
  - el aviso en la campana llega el día del cumpleaños a partir de las 8:00.
- **Automatizado en:** `BirthdayTests.cs`, `birthday-settings.spec.ts`.
- [x] Hecho

#### BL-39 · App instalable (PWA)
- **Comprueba:**
  1. En Chrome o Edge, F12 › **Application** › **Manifest** y **Service workers**.
  2. **Ajustes › Apariencia** → «App en tu móvil u ordenador» → **Instalar la app** (o el icono de instalar de la barra de direcciones).
  3. F12 › **Network** › **Offline**: mira el panel y recarga otra página.
  4. En un móvil real hace falta https, así que se prueba en un entorno desplegado. En iPhone: Safari → Compartir → **Añadir a pantalla de inicio**.
- **Debes ver:**
  - manifiesto sin errores, iconos y service worker activo;
  - la app se abre en su propia ventana, en `/dashboard`;
  - sin red: el aviso «Sin conexión.» en el panel y la página «Sin conexión» con **Reintentar** al navegar;
  - **Application › Cache storage** solo guarda ficheros estáticos e iconos, nunca respuestas de `/api/`.
- **En desarrollo (`npm start`)** el service worker no se registra, y si había uno se borra al cargar. Así, F5 no sirve ficheros viejos tras reiniciar el servidor (era el error «504 Outdated Optimize Dep»). Para probar la PWA en local, ejecuta en la consola del navegador `localStorage.setItem('zezame:pwa-dev', '1')` y recarga. El E2E lo hace solo. Con `npm run build:prod` se registra siempre.
- **Para limpiar después:** **Application › Service workers › Unregister** y **Storage › Clear site data** (y `localStorage.removeItem('zezame:pwa-dev')`).
- **Automatizado en:** `pwa.spec.ts`, `pwa-assets.spec.ts`, E2E `pwa.spec.ts`.
- [x] Hecho

### Mejoras tras la primera verificación

Lo que salió al recorrer la guía. Entra con las cuentas del §2.

#### F5 sin errores en desarrollo
- **Antes:** F5 llenaba la consola de `504 (Outdated Optimize Dep)` y había que hacer Ctrl+F5.
- **Comprueba:** con `npm start` en marcha, entra en el panel; para el frontend, arráncalo otra vez y pulsa F5.
- **Debes ver:** la página carga sin errores en la consola. F12 › **Application › Service workers** está vacío.
- **Automatizado en:** `pwa.spec.ts`.
- [ ] Hecho

#### Quién gestiona un proyecto
- **Comprueba:**
  1. Como `lucia.demo` → **Proyectos**.
  2. Como `inigo.demo` → **Proyectos** → **Ver** en «Web corporativa» → cambia la **Fecha de finalización** → **Guardar**; vuelve a abrirlo y quítala con la ✕.
- **Debes ver:**
  - Lucía no ve el menú de los tres puntos (editar o borrar), y en **Ver** solo lee los datos («Detalles del proyecto»);
  - Íñigo cambia y quita la fecha de finalización.
- **Automatizado en:** `ProjectManagementTests.cs`.
- [ ] Hecho

#### Ventanas, sesión y registro
- **Comprueba:**
  1. Abre cualquier ventana (por ejemplo **Nueva tarea** o el «+» del temporizador) e intenta desplazar la página con la rueda del ratón.
  2. Entra con el formulario de **Iniciar sesión** y después **Cerrar sesión**.
  3. En la web pública, **Empezar gratis**, en una pantalla de portátil.
- **Debes ver:**
  - con una ventana abierta, la página de fondo no se mueve;
  - al cerrar sesión vuelves a la portada sin que se abra el formulario de entrada;
  - el registro, más ancho y en dos columnas, cabe sin desplazar.
- [ ] Hecho

#### Panel del temporizador y meta del día
- **Comprueba:** como `lucia.demo`, el panel en un portátil y en el móvil (F12 › modo dispositivo). Empieza el temporizador un minuto.
- **Debes ver:**
  - en pantalla ancha, el temporizador a la izquierda (2/3) y las 4 tarjetas en una cuadrícula de 2×2 a la derecha; en el móvil, uno debajo de otro;
  - dentro del temporizador, el anillo de la **meta del día**: el porcentaje, lo que llevas, la meta y lo que te falta (o «Hoy no tienes jornada prevista» en un día sin jornada);
  - **Hoy**, **Esta semana**, **Este mes** abren su desglose.
- [ ] Hecho

#### Página de notificaciones
- **Comprueba:** como `lucia.demo` → campana → **Ver todas las notificaciones**.
  1. Filtra por **Sin leer** y por tipo (**Tareas y proyectos**, **Correcciones**…).
  2. Pulsa una notificación.
  3. Marca varias con las casillas → **Marcar leídas** / **Marcar no leídas** / **Borrar**.
  4. En una sola: el botón para marcarla como leída o no leída y la papelera.
- **Debes ver:**
  - los filtros cambian la lista y el contador «Tienes N sin leer»; con más de 20 hay **Anterior / Siguiente**;
  - al pulsarla se marca como leída y te lleva a lo que avisa: Proyectos (tareas), Calendario (correcciones resueltas), Equipo › Correcciones (correcciones por aprobar, como responsable), Ajustes › Seguridad (dos pasos);
  - borrar varias pide confirmación;
  - el número de la campana se actualiza.
- **Automatizado en:** `NotificationPageTests.cs`, `notifications.spec.ts`.
- [ ] Hecho

#### Colores de IDATIS
- **Comprueba:** la portada, el panel, Equipo, Facturación y **Ajustes › Apariencia** en modo claro y oscuro; abre **Eliminar proyecto** y entra con una contraseña errónea; mira un email en `api.log`, el icono de la pestaña y la página «Sin conexión».
- **Debes ver:**
  - la paleta «Petróleo + ámbar» (el petróleo del pie de idatis.org, `#2E849C`, con ámbar de acento), con textos legibles en los dos modos;
  - los errores y las acciones peligrosas (borrar, dar de baja, suspender, revocar) en rojo, no en petróleo;
  - los emails, el icono y la página «Sin conexión» con los mismos colores;
  - los botones principales en un mismo degradado de petróleo con texto blanco (sin tonos grisáceos); el ámbar solo como acento (Exportar, Pausar, avisos);
  - el éxito en verde y los avisos en ámbar oscuro, legibles en los dos modos;
  - todas las ventanas con el mismo fondo oscuro detrás y el mismo panel; el foco de los campos, siempre en petróleo;
  - el logo nuevo (anillo de la jornada con agujas y punto ámbar, sobre petróleo) en la pestaña, la portada, el menú lateral y la app instalada. Si la pestaña sigue con el icono antiguo, recarga con Ctrl+F5;
  - separación entre los bloques de cada página (p. ej. **Equipo**: resumen, «Ahora mismo» y pestañas; **Temporizador**: reloj y cumpleaños).
- [ ] Hecho

---

## 5. Comprobaciones generales

Lo que no pertenece a un solo punto pero conviene revisar antes de cada entrega.

### 5.1 Seguridad
- [ ] **Sesión:** con sesión iniciada, F12 › Application › **Local storage** no tiene tokens; la cookie `zezame_rt` es **HttpOnly**, **Secure** y **SameSite**.
- [ ] **Fuerza bruta:** 5 contraseñas erróneas seguidas para la misma cuenta → «Demasiados intentos fallidos…» durante 15 min. Con BL-37, el bloqueo vale para todas las organizaciones de ese email.
- [ ] **Límite por IP:** con la API arrancada sin `RateLimiting__*`, más de 10 logins en un minuto → 429 en español.
- [ ] **Mensajes neutros:** login con email inexistente y con contraseña mal dan el mismo mensaje.
- [ ] **XSS:** un proyecto o tarea llamado `<img src=x onerror=alert(1)>` se muestra como texto.
- [ ] **Errores 500:** no muestran detalles internos (pila, SQL).

### 5.2 Aislamiento entre organizaciones
- [ ] Como `bruno.demo`, nada de A en Proyectos, Equipo, Informes, Calendario ni cumpleaños.
- [ ] Copia de la barra de direcciones un id de proyecto o persona de A y ábrelo con la sesión de Bruno: «no existe» (404), nunca los datos.
- [ ] La auditoría de la API (§3) lo comprueba endpoint por endpoint (`API-TEN-*`).

### 5.3 Roles

| Qué | Propietario | Admin | Responsable | Empleado |
|---|---|---|---|---|
| Ver **Equipo** y **Facturación** | Sí | Sí | Equipo (solo lectura) | No |
| Invitar | Sí | Sí (roles inferiores) | No | No |
| Cambiar roles, desactivar, dar de baja | Sí | A roles inferiores | No | No |
| Hacer propietario a otra persona | Sí | No | No | No |
| Ver informes de otras personas | Todas | Todas | Las de sus proyectos | Solo los suyos |
| Aprobar correcciones | Sí | Sí | De su proyecto, no las suyas | No |

- [ ] Comprueba cada columna con `jose.demo`, `ana.demo`, `inigo.demo` y `lucia.demo`.
- [ ] Nadie se gestiona a sí mismo desde Equipo ni actúa sobre alguien de rol igual o superior.

### 5.4 Facturación (opcional, necesita Stripe en modo de prueba)
- [ ] Sin claves de Stripe, **Facturación** muestra el plan Gratis y explica que el pago no está disponible.
- [ ] Con claves de prueba (`Stripe__SecretKey`, `Stripe__WebhookSecret`, `stripe listen`), contrata un plan con la tarjeta de prueba `4242 4242 4242 4242` y comprueba que cambian las plazas. Ver `docs/ROADMAP.md` (facturación).

### 5.5 Administración de la plataforma
- [ ] Entra como `plataforma.demo`: se abre `/platform` (no el panel de una organización).
- [ ] **Organizaciones**: busca «Ñandú» o «Beta»; abre una y mira suscripción, uso y miembros.
- [ ] **Suspender** una organización: sus personas no pueden entrar al momento. **Reactivar**.
- [ ] **Auditoría**: cada acción anterior queda registrada con quién y cuándo.

### 5.6 Accesibilidad y presentación
- [ ] Todo se puede hacer solo con el teclado, con el foco visible.
- [ ] **Ajustes › Apariencia**: tema Claro, Oscuro y Sistema; todo se lee bien en los dos.
- [ ] A 320, 375 y 768 px no hay desborde (BL-33).
- [ ] Zoom del navegador al 200 %: nada se corta.

---

## 6. Limpieza

Al terminar, para la API y el frontend (Ctrl+C en sus terminales) y borra la base de pruebas y el log:

```powershell
docker rm -f zezame-guia-db
```
```powershell
Remove-Item api.log
```

Si probaste la PWA, borra también su service worker en el navegador (BL-39).

---

## 7. Mantenimiento de esta guía

- Una mejora nueva añade su punto en el §4 con el mismo formato y, si crea datos, los añade a
  `scripts/seed_demo.py`.
- Si cambia un texto visible que esta guía cita, actualízalo aquí en el mismo cambio.
- Los números esperados del §3 cambian con cada prueba nueva: actualízalos al añadir pruebas.
