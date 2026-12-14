# TaskFlow Backend — Oracle Database 19c + .NET

Backend de **TaskFlow** (Evaluación Final, Ingeniería de Software II). Reemplaza la persistencia en
LocalStorage del Consolidado 2 por una API .NET que **solo invoca Stored Procedures** de Oracle 19c.

Frontend: https://github.com/UDR1845/TaskFlow (rama `feature/oracle-api-integration`).

## Arquitectura

```text
Angular (TaskFlow)
  └─ TaskApiRepository ──HTTP──► TaskFlow.Api      Controladores (Apis/), middleware de errores, /health
                                   └─ TaskFlow.Core     Casos de uso (Application/), interfaces, registro DI
                                       └─ TaskFlow.Access   Repositorios + StoredProcedure (CallableStatement) + pool ODP.NET
                                           └─ Oracle 19c    PKG_TASK · PKG_TASK_BATCH · PKG_AUDIT · PKG_TF_ERRORS
TaskFlow.Models: DTOs, Parameter Objects (TaskQuery, TaskWriteRequest), TaskBatch, BusinessException
```

Misma separación por capas que `Customers-Backend` (Api / Core / Access / Models), simplificada al alcance del proyecto.

## Base de datos (`database/oracle`)

| Carpeta | Contenido |
|---|---|
| `init/` | Creación del usuario `TASKFLOW` (SYSDBA) y script para la imagen Docker 19c |
| `migrations/` | Migraciones versionadas Flyway: `V1` esquema, `V2` contrato de errores, `V3` auditoría, `V4` PKG_TASK, `V5` PKG_TASK_BATCH |
| `tests/` | Pruebas PL/SQL ejecutables (29 casos: éxito, bordes, ROLLBACK, batch) |

**Packages**

| Package | Procedimientos | Funciones | Técnicas |
|---|---|---|---|
| `PKG_TASK` | `SP_CREATE`, `SP_UPDATE`, `SP_TOGGLE`, `SP_DELETE`, `SP_GET`, `SP_LIST`, `SP_SUMMARY` | `FN_PRIORITY_ID`, `FN_IS_OVERDUE` | SAVEPOINT/COMMIT/ROLLBACK, `FOR UPDATE WAIT 5`, paginación `OFFSET/FETCH` con `SYS_REFCURSOR`, parámetros IN/OUT/IN OUT |
| `PKG_TASK_BATCH` | `SP_OPEN_BATCH`, `SP_STAGE_ROWS`, `SP_PROCESS_BATCH`, `SP_IMPORT`, `SP_PURGE_COMPLETED`, `SP_BATCH_ERRORS` | `FN_BATCH_STATUS`, `FN_VALIDATE_ROW` | `BULK COLLECT ... LIMIT 1000`, `FORALL ... SAVE EXCEPTIONS`, COMMIT por bloque, arreglos asociativos |
| `PKG_AUDIT` | `SP_LOG`, `SP_LOG_ERROR` (autónoma), `SP_LIST` | `FN_COUNT_ACTIONS` | `PRAGMA AUTONOMOUS_TRANSACTION` |
| `PKG_TF_ERRORS` | — | — | Códigos `RAISE_APPLICATION_ERROR` -20001..-20099 → HTTP 400/404/409/500 |

## Ejecución local (Oracle 19c instalado, sin Docker)

```powershell
.\scripts\db-local.ps1 -Action setup     # crea TASKFLOW en ORCLPDB (requiere SYSDBA por SO)
.\scripts\db-local.ps1 -Action migrate   # aplica V1..V5 y valida que todo esté VALID
.\scripts\db-local.ps1 -Action test      # pruebas PL/SQL
.\scripts\db-local.ps1 -Action info      # muestra el servicio de la PDB / cadena de conexión
dotnet run --project src/TaskFlow.Api --launch-profile http   # http://localhost:5080/swagger
```

Si la PDB usa dominio (ej. `orclpdb.midominio.com`), ajustar `Data Source` en `appsettings.Development.json`.

## Pruebas

```powershell
dotnet test TaskFlow.slnx --filter "Category!=Integration"          # unitarias + contrato HTTP (sin BD)
$env:TASKFLOW_DB = "User Id=taskflow;Password=TaskFlow2026;Data Source=//localhost:1521/ORCLPDB"
dotnet test TaskFlow.slnx --collect:"XPlat Code Coverage"           # + integración contra Oracle
dotnet run -c Release --project tests/TaskFlow.LoadTest -- --rows 10000   # carga antes vs después
```

Resultado de referencia en Oracle 19c local: [docs/evidencias/load-test-oracle19c-local.md](docs/evidencias/load-test-oracle19c-local.md).

## Docker / QA

```powershell
copy .env.example .env
docker login container-registry.oracle.com        # imagen oficial database/enterprise:19.3.0.0
docker compose up -d --build                      # Oracle 19c + Flyway + API (http://localhost:8080)
docker compose --profile full up -d --build       # + frontend (http://localhost:8081)
```

## CI/CD (`.github/workflows/ci-cd.yml`)

1. **build**: `dotnet format` (lint), compilación con analizadores como error (incluye complejidad ciclomática CA1502 ≤ 10), pruebas unitarias.
2. **database**: Oracle XE en contenedor, migraciones Flyway, verificación de objetos válidos, pruebas PL/SQL, pruebas de integración con cobertura, prueba de carga de 10 000 registros.
3. **deploy-qa**: `docker compose` (Oracle + Flyway + API), smoke test HTTP y publicación de la imagen en GHCR (solo `main`).

## Flujo de ramas

`main` ← `release` vía PR · `develop` ← `feature/*` vía PR con revisión de pares. Ramas sugeridas:
`feature/oracle-schema`, `feature/oracle-plsql-packages`, `feature/dal-refactoring`, `feature/qa-tests`, `feature/ci-cd-docker`.
