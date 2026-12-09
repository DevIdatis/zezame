# Zezame

> Aplicación de **registro de tiempo laboral** para equipos. En la línea de Sesame: fichar la jornada,
> hacer pausas, asociar cada sesión a un proyecto y una actividad, y verlo todo en un calendario y en
> reportes.

**Stack:** Angular 20 · .NET 8 (ASP.NET Core) · PostgreSQL · SignalR · JWT

---

## Qué es y para qué sirve

El corazón de Zezame es un **cronómetro**: el usuario ficha cuando empieza a trabajar, hace pausas
cuando descansa y detiene la jornada al terminar. Cada entrada de tiempo puede asociarse a un
**proyecto** y a una **actividad** concreta, de modo que después se sabe en qué se fue el tiempo.

Sobre esa base añade:

- **Proyectos** con miembros, tareas, progreso y estado.
- **Calendario** con mapa de calor de horas por día y detalle diario.
- **Reportes** de productividad: totales, gráfico semanal, reparto por proyecto y ranking de equipo.
- **Ajustes** de perfil, apariencia (tema claro/oscuro) y seguridad.

El estado del cronómetro se sincroniza **en tiempo real** entre pestañas y dispositivos mediante SignalR.

---

## Arquitectura

Tres piezas: una **SPA de Angular** en el navegador, una **API REST** en .NET que aplica la lógica y
la seguridad, y una base de datos **PostgreSQL**. El backend sigue una arquitectura por capas
(Dominio · Infraestructura · Api). Además del REST clásico, un canal **SignalR** empuja los cambios
del cronómetro al instante.

```mermaid
flowchart LR
    A["Angular 20<br/>SPA + SSR (navegador)"]
    B["API .NET 8<br/>ASP.NET Core"]
    C["PostgreSQL<br/>base de datos"]

    A -- "REST · JWT" --> B
    B -. "SignalR · tiempo real" .-> A
    B -- "EF Core / Npgsql" --> C
```

> El cronómetro viaja por REST para guardarse y por SignalR para reflejarse al instante en cada cliente.

---

## Tecnologías

| Capa | Herramientas |
|---|---|
| **Frontend** | Angular 20 (standalone, signals, control-flow), SSR, Tailwind 3, lucide-angular, `@microsoft/signalr`, RxJS |
| **Backend** | ASP.NET Core (API REST), EF Core (Npgsql), SignalR, JWT Bearer, BCrypt, Swagger |
| **Datos e infra** | PostgreSQL 15 (Docker), migraciones EF, `user-secrets`, Clean Architecture |

---

## Modelo de datos

Todas las entidades comparten `Id`, fechas de creación/actualización y borrado lógico (`IsDeleted`).

| Entidad | Descripción |
|---|---|
| **Organization** | Tenant del SaaS: nombre, `IsActive`. |
| **Plan** / **Subscription** | Catálogo de planes (Gratis, Starter, Business) y suscripción de cada organización, de la que sale el límite de plazas. |
| **PlatformAuditLog** | Registro de las acciones de los administradores de plataforma (suspender, reactivar, cambiar plan). |
| **User** | Email, contraseña (hash BCrypt), nombre, `Role` (Owner/Admin/Manager/Employee), `IsActive`, `EmailConfirmed`, organización. |
| **Invitation** | Invitación a una organización con un rol: hash del token, caducidad y estado (Pending/Accepted/Revoked; Expired se deriva de la fecha). |
| **Project** / **ProjectMember** | Proyecto de la organización y su equipo. |
| **Activity** | Tarea dentro de un proyecto. |
| **TimeEntry** | El fichaje: inicio, fin, duración, `Type` (**Work** o **Break**), proyecto y actividad opcionales. |
| **RefreshToken** / **UserToken** | Sesiones revocables y tokens de verificación de email y reset de contraseña (solo se guarda su hash). |
| **Notification** | Avisos dentro de la aplicación. |

---

## Roles y seguridad

El registro público crea una **organización** y convierte a quien se registra en su **Owner**. El resto
de personas entra por **invitación** desde la página *Equipo*.

| Rol | Puede |
|---|---|
| `Employee` | Fichar su tiempo, ver sus proyectos, su calendario y sus reportes. |
| `Manager` | Además: crear y gestionar proyectos y actividades, ver el equipo y el ranking. |
| `Admin` | Además: invitar personas y gestionar a Managers y Employees, y todos los proyectos. |
| `Owner` | Además: gestionar Admins y transferir la propiedad. |

Por encima de las organizaciones está el **administrador de plataforma** (`IsPlatformAdmin`, sin organización).
Desde el panel `/platform` ve todas las organizaciones, las suspende o reactiva y asigna planes sin cobro, y
cada acción queda auditada.

- Access token JWT de 15 min, solo en memoria, y refresh token rotatorio de 7 días en una cookie HttpOnly.
  Bloqueo de cuenta tras 5 intentos fallidos, límites de peticiones y cabeceras de seguridad. El rol, el estado y la organización
  se leen de la base de datos **en cada petición**: desactivar a alguien o cambiar su rol surte efecto al instante.
- Aislamiento multi-tenant con *query filters* de EF Core y validación de pertenencia en cada escritura.
- Detalle completo en [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md). Estado de las fases en
  [`docs/ROADMAP.md`](docs/ROADMAP.md).

---

## Cómo ejecutarla en local

### 1. Base de datos (Docker)

La app espera la base `zezame_db` en el puerto 5432.

```bash
docker run --name zezame-db -e POSTGRES_USER=postgres \
  -e POSTGRES_PASSWORD=masterkey -e POSTGRES_DB=zezame_db \
  -p 5432:5432 -d postgres
```

### 2. Backend (.NET)

Configura los secretos, aplica las migraciones y arranca la API en `https://localhost:7107`.

```bash
cd zezame-backend

# claves fuera del repo (una sola vez)
dotnet user-secrets set "Jwt:Key" "<clave-de-32+-caracteres>" --project Zezame.Api
dotnet user-secrets set "ConnectionStrings:Default" \
  "Host=localhost;Port=5432;Database=zezame_db;Username=postgres;Password=masterkey" --project Zezame.Api

dotnet ef database update -p Zezame.Infrastructure -s Zezame.Api
dotnet run --project Zezame.Api --launch-profile https
```

Sin `RESEND_APITOKEN`, los emails (verificación, reset, invitaciones) no se envían: se escriben en el
log de la API con su enlace (`Email:Provider=Log`). Para enviar de verdad, define `RESEND_APITOKEN`
(o `Email:Provider=Resend`).

### Pagos con Stripe (modo de pruebas)

Sin `Stripe:SecretKey`, Facturación muestra los planes pero no permite contratar. Para probar pagos:

```bash
cd zezame-backend
dotnet user-secrets set "ApiKeys:Stripe" "sk_test_..." --project Zezame.Api   # o Stripe:SecretKey
# Reenvía los webhooks a la API local (--skip-verify: certificado de desarrollo).
# Con STRIPE_API_KEY definida no hace falta "stripe login"; "stripe listen --print-secret" muestra el whsec_...
stripe listen --forward-to https://localhost:7107/api/billing/webhook --skip-verify
dotnet user-secrets set "Stripe:WebhookSecret" "whsec_..." --project Zezame.Api
```

Los productos de Stripe de cada plan se configuran en `Stripe:Products` (ver `appsettings.Development.json`).
Para pagar, usa la tarjeta de prueba `4242 4242 4242 4242` con cualquier fecha futura y cualquier CVC.

### Administrador de plataforma

No hay registro público para este rol. Se crea con el Migrator; la contraseña se pasa por variable de entorno
para que no quede en el historial. Comprueba antes a qué base apunta la cadena de conexión: el comando la muestra.

```powershell
$env:ZEZAME_PLATFORM_ADMIN_PASSWORD = "<mínimo 12 caracteres, mayúscula, minúscula y número>"
dotnet run --project Zezame.Migrator -- create-platform-admin --email admin@tu-dominio.com --name "Tu nombre"
Remove-Item Env:ZEZAME_PLATFORM_ADMIN_PASSWORD
```

Al iniciar sesión con esa cuenta se abre el panel `/platform`.

### Tests del backend

Tests de integración con PostgreSQL **desechable** (Testcontainers). Necesitan Docker en marcha y
nunca tocan la base de desarrollo.

```bash
cd zezame-backend
dotnet test
```

> Swagger queda disponible en `https://localhost:7107/swagger` en desarrollo.

### 3. Frontend (Angular)

Instala dependencias y sirve la SPA en `http://localhost:4200`.

```bash
cd zezame-frontend
npm install
npm start
```

---

## Estructura del repositorio

```
zezame-backend/            # API .NET (Clean Architecture)
  Zezame.Domain/           # entidades y contratos (interfaces)
  Zezame.Infrastructure/   # EF Core, repositorios, migraciones
  Zezame.Api/              # controladores, servicios, SignalR, JWT
  Zezame.Migrator/         # aplica migraciones (Docker)
  Zezame.Tests/            # tests de integración (Testcontainers)
zezame-frontend/           # SPA Angular 20
  src/app/core/            # servicios, guard, interceptor, modelos
  src/app/auth/            # login / registro
  src/app/dashboard/       # timer, proyectos, calendario, reportes, ajustes
  src/app/shared/          # landing, navbar, sidebar, modales
docs/                      # documentación y plan de migración
```

---

## Documentación

- **Documentación visual (página):** `docs/zezame-overview.html`
- **Roadmap SaaS y estado de las fases:** [`docs/ROADMAP.md`](docs/ROADMAP.md)
- **Arquitectura y decisiones:** [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)
- **Plan de migración React → Angular:** [`docs/PLAN-MIGRACION-PLANTILLA.md`](docs/PLAN-MIGRACION-PLANTILLA.md)
