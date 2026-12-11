# Pruebas E2E y auditoría de la API (BL-25)

Dos comprobaciones de extremo a extremo que se ejecutan en CI (`.github/workflows/ci.yml`, trabajo `e2e`)
y que también se pueden lanzar en local. Para comprobar a mano cada mejora del roadmap, con datos de
prueba ya preparados, ver `docs/QA/GUIA_DE_VERIFICACION.md`.

| Qué | Dónde | Cubre |
|---|---|---|
| Pruebas E2E (Playwright, Chromium) | `e2e/tests/` | Alta de una organización y nuevo inicio de sesión · email ya registrado · temporizador (empezar, recargar, pausar, reanudar, detener) · informe por persona con el escenario de cálculo y exportación a Excel · resumen mensual · app instalable (manifiesto, service worker, sin conexión) · misma persona en dos organizaciones (elegir al entrar y cambiar) |
| Auditoría de la API | `docs/QA/scripts/api_audit.py` | ~155 comprobaciones: autenticación, roles, aislamiento entre organizaciones, cuentas enlazadas, invitaciones, tareas, registros, informes, exportaciones, seguridad |
| Escenario de cálculo | `zezame-backend/Zezame.Tests/CalculationScenarioTests.cs` | El resultado conocido de la auditoría (§6) en todos los informes; corre con `dotnet test` |

> **Solo contra una base de datos vacía y de pruebas.** Ambas crean organizaciones y usuarios.
> `api_audit.py` usa cuentas fijas (`owner.a@zezame.test`…): necesita una base recién creada.

## En local

Requisitos: Docker, .NET 8, Node 22, Python 3.10+.

1. Una base PostgreSQL de usar y tirar, con las migraciones aplicadas:

   ```powershell
   docker run -d --name zezame-e2e-db -e POSTGRES_USER=zezame -e POSTGRES_DB=zezame_e2e -e POSTGRES_HOST_AUTH_METHOD=trust -p 127.0.0.1:5434:5432 postgres:18
   $env:ConnectionStrings__Default = "Host=127.0.0.1;Port=5434;Database=zezame_e2e;Username=zezame"
   dotnet run --project zezame-backend/Zezame.Migrator
   ```

2. Pruebas E2E. Playwright arranca la API (perfil `https`, emails al log) y el frontend (`ng serve`)
   si no están ya en marcha:

   ```powershell
   cd e2e
   npm ci
   npx playwright install chromium
   npx playwright test
   ```

   Si ya tienes la API en marcha, Playwright la reutiliza: arráncala con
   `RateLimiting__AuthPermitLimit=200` o más, porque las pruebas inician sesión muchas veces
   seguidas y el límite por defecto (10 por minuto) acaba en 429.

   La contraseña de las cuentas de prueba se genera en cada ejecución (o `E2E_PASSWORD`).
   Informe HTML: `npx playwright show-report`.

3. Auditoría de la API (sobre una base recién creada; necesita la API con el log en un fichero para
   leer los enlaces de invitación y de recuperación, y un administrador de plataforma de prueba):

   ```powershell
   $env:ZEZAME_PLATFORM_ADMIN_PASSWORD = "<contraseña de prueba>"
   dotnet run --project zezame-backend/Zezame.Migrator -- create-platform-admin --email platform.qa@zezame.test --name "Plataforma QA"
   $env:Email__Provider = "Log"; $env:RateLimiting__AuthPermitLimit = "500"; $env:RateLimiting__ApiPermitLimit = "5000"
   dotnet run --project zezame-backend/Zezame.Api --launch-profile https > api.log
   # en otra terminal:
   $env:QA_PASSWORD = "<la misma contraseña de prueba>"; $env:QA_API_LOG = "api.log"; $env:QA_SKIP_SLOW = "1"
   python docs/QA/scripts/api_audit.py
   ```

   Termina con código 1 si alguna comprobación falla. Una limitación conocida y ya planificada puede
   marcarse con `known=` y su elemento del roadmap: sale como `KNOWN` y no hace fallar. Hoy no hay
   ninguna; cuando se resuelva una, quita la marca.

   El script lee el log en UTF-8 o UTF-16 (lo que escribe `>` en Windows PowerShell 5.1).

## Mantenimiento

- Un cambio de comportamiento intencionado que rompa `api_audit.py` o el escenario de cálculo se
  corrige actualizando la expectativa **en el mismo cambio**, explicando por qué.
- Los selectores de Playwright usan textos y nombres accesibles (`getByRole`, `getByLabel`):
  si cambias un texto visible, actualiza la prueba.
