# Prueba de carga TaskFlow — 2026-12-13 18:55

Volumen: 10000 registros · núcleos lógicos: 20 · Microsoft Windows NT 10.0.26300.0

| Escenario | Estrategia | Operaciones | Tiempo total (ms) | Throughput (op/s) | p50 (ms) | p95 (ms) |
|---|---|---:|---:|---:|---:|---:|
| Inserción masiva | ANTES: INSERT+COMMIT por fila (SQL embebido) | 10000 | 17439 | 573.4 | - | - |
| Inserción masiva | DESPUÉS: PKG_TASK_BATCH.SP_IMPORT (FORALL/BULK COLLECT) | 10000 | 475 | 21072.3 | - | - |
| Consulta paginada | ANTES: SELECT de todo + filtro/orden/contadores en memoria | 50 | 1109 | 45.1 | - | - |
| Consulta paginada | DESPUÉS: PKG_TASK.SP_LIST + SP_SUMMARY (SYS_REFCURSOR) | 50 | 355 | 140.7 | - | - |
| Concurrencia | DESPUÉS: 50 SP_LIST simultáneos (pool ODP.NET) | 50 | 355 | 141.0 | 168.4 | 345.0 |

- **Inserción masiva**: 36.7x más rápido (97.3% menos tiempo).
- **Consulta paginada**: 3.1x más rápido (68.0% menos tiempo).
