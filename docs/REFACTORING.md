# Refactorizaciones derivadas de la migración a Oracle 19c

Código "antes" = rama `develop` del frontend TaskFlow (Consolidado 2).
Código "después" = rama `feature/oracle-api-integration` del frontend + este backend.

## R1. Extract Class — `TaskService` → `TaskService` + `TaskApiRepository` + packages PL/SQL

**Antes** (`src/app/core/services/task.service.ts`): una clase con estado, persistencia, validación y normalización.

```ts
private loadTasks(): Task[] { const stored = localStorage.getItem(this.storageKey); ... this.normalizeTasks(tasks) }
private saveTasks(): void { localStorage.setItem(this.storageKey, JSON.stringify(this.tasksSignal())); }
private isValidTask(task: unknown): task is StoredTask { ... 15 condiciones ... }
private normalizeTasks(tasks: unknown[]): Task[] | null { ... }
```

**Después**: `TaskApiRepository` (acceso a datos HTTP), `TaskService` (solo estado de pantalla),
validación en `PKG_TASK.validate_text` / `FN_PRIORITY_ID` y `PKG_TASK_BATCH.FN_VALIDATE_ROW`.

**Mejora**: cada clase tiene una sola razón de cambio; la persistencia puede cambiar sin tocar la vista.

## R2. Replace Inline SQL / In-Memory Logic with Stored Procedure Call

**Antes** (`task-dashboard.utils.ts` + línea base de carga `InlineSqlBaseline.cs`):

```ts
export function filterTasks(tasks, status, priority, searchTerm) { return tasks.filter(...) }
export function sortTasks(tasks, order) { return [...tasks].sort(...) }
```
```csharp
command.CommandText = "INSERT INTO tf_task (...) VALUES (:title, ...)";   // una ida y vuelta por fila
command.CommandText = "SELECT ... FROM tf_task t JOIN tf_priority p ...";  // trae todo y filtra en memoria
```

**Después** (`TaskRepository.cs`):

```csharp
using var sp = new StoredProcedure(connection, TaskProcedures.List)
    .In("p_status", OracleDbType.Varchar2, query.Status) ...;
var cursor = sp.Cursor("p_cursor");
await sp.ExecuteAsync(cancellationToken);
```

**Mejora**: la app no contiene SQL de negocio; filtros, orden y paginación (`OFFSET/FETCH`) se ejecutan
junto a los datos. Medido: consulta 3.1x más rápida e inserción masiva 36.7x más rápida.

## R3. Introduce Parameter Object — `TaskQuery` / `TaskWriteRequest`

**Antes**: `filterTasks(tasks, status, priority, searchTerm)` + `sortTasks(tasks, order)` + `Omit<Task, 'id'|'completed'|'createdAt'>`.

**Después**: `TaskQuery { status, priority, search, sort, page, pageSize }` (TS y C#) se transporta completo
hasta `PKG_TASK.SP_LIST`; `TaskWriteRequest` para crear/editar.

**Mejora**: agregar un filtro no cambia firmas en 4 capas; el contrato es explícito y probado (`ApiContractTests`).

## R4. Encapsulate Collection — `TaskBatch` y `tasks` de solo lectura

**Antes**: `tasksSignal.update(tasks => [newTask, ...tasks])` — cualquier método mutaba el arreglo.

**Después**: `TaskService.tasks` es `computed<readonly Task[]>`; en backend `TaskBatch` guarda la lista privada
y solo expone `Rows` (solo lectura) y las columnas para array binding (`Titles()`, `Priorities()`...).

**Mejora**: nadie fuera de la clase dueña puede alterar la colección; el array binding a PL/SQL queda encapsulado.

## R5 (adicional). Replace Error Code with Exception — `OracleErrorMapper`

Los `RAISE_APPLICATION_ERROR(-200xx)` se traducen a `BusinessException(ErrorKind)` en un solo punto;
el middleware los convierte en ProblemDetails 400/404/409 sin que la API conozca Oracle.
