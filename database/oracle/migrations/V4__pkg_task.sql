-- =============================================================================
-- V4 - PKG_TASK: reglas de negocio y operaciones transaccionales de tareas
-- Reemplaza la lógica que en el Consolidado 2 vivía en el navegador
-- (TaskService + task-dashboard.utils: validación, filtros, orden y vencimiento).
--
-- Contrato:
--   fn_priority_id   código de prioridad -> id (o -20003)
--   fn_is_overdue    regla de vencimiento (1/0), usable dentro de SQL
--   sp_create        IN datos, OUT id generado            (SAVEPOINT/COMMIT/ROLLBACK)
--   sp_update        IN datos completos                    (FOR UPDATE WAIT, SAVEPOINT)
--   sp_toggle        IN id, OUT nuevo estado               (FOR UPDATE WAIT, SAVEPOINT)
--   sp_delete        IN id                                 (SAVEPOINT/COMMIT/ROLLBACK)
--   sp_get           IN id, OUT SYS_REFCURSOR
--   sp_list          filtros IN, página IN OUT, total OUT, OUT SYS_REFCURSOR (paginado)
--   sp_summary       OUT totales para el tablero
-- =============================================================================
CREATE OR REPLACE PACKAGE pkg_task AS

  c_max_page_size CONSTANT PLS_INTEGER := 100;

  FUNCTION fn_priority_id (p_code IN VARCHAR2) RETURN NUMBER;

  FUNCTION fn_is_overdue (
    p_due_date   IN DATE,
    p_completed  IN NUMBER,
    p_reference  IN DATE DEFAULT NULL
  ) RETURN NUMBER;

  PROCEDURE sp_create (
    p_title        IN  VARCHAR2,
    p_description  IN  VARCHAR2,
    p_priority     IN  VARCHAR2,
    p_due_date     IN  DATE,
    p_task_id      OUT NUMBER
  );

  PROCEDURE sp_update (
    p_task_id      IN NUMBER,
    p_title        IN VARCHAR2,
    p_description  IN VARCHAR2,
    p_priority     IN VARCHAR2,
    p_due_date     IN DATE,
    p_completed    IN NUMBER DEFAULT NULL
  );

  PROCEDURE sp_toggle (
    p_task_id    IN  NUMBER,
    p_completed  OUT NUMBER
  );

  PROCEDURE sp_delete (p_task_id IN NUMBER);

  PROCEDURE sp_get (
    p_task_id  IN  NUMBER,
    p_cursor   OUT SYS_REFCURSOR
  );

  PROCEDURE sp_list (
    p_status     IN     VARCHAR2,
    p_priority   IN     VARCHAR2,
    p_search     IN     VARCHAR2,
    p_sort       IN     VARCHAR2,
    p_page       IN OUT NUMBER,
    p_page_size  IN OUT NUMBER,
    p_total      OUT    NUMBER,
    p_cursor     OUT    SYS_REFCURSOR
  );

  PROCEDURE sp_summary (
    p_total      OUT NUMBER,
    p_pending    OUT NUMBER,
    p_completed  OUT NUMBER,
    p_overdue    OUT NUMBER
  );

END pkg_task;
/

CREATE OR REPLACE PACKAGE BODY pkg_task AS

  -- ---------------------------------------------------------------------------
  -- Privados
  -- ---------------------------------------------------------------------------
  PROCEDURE validate_text (p_title IN VARCHAR2, p_description IN VARCHAR2) IS
  BEGIN
    IF p_title IS NULL OR TRIM(p_title) IS NULL THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_title_required, 'El título es obligatorio');
    END IF;
    IF LENGTH(TRIM(p_title)) > 80 THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_value_too_long, 'El título admite máximo 80 caracteres');
    END IF;
    IF LENGTH(TRIM(p_description)) > 300 THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_value_too_long, 'La descripción admite máximo 300 caracteres');
    END IF;
  END validate_text;

  PROCEDURE lock_task (p_task_id IN NUMBER) IS
    l_id tf_task.task_id%TYPE;
  BEGIN
    -- Espera acotada: evita que una petición quede bloqueada indefinidamente
    -- cuando otra sesión mantiene la fila (riesgo R1 de la matriz).
    SELECT task_id INTO l_id
      FROM tf_task
     WHERE task_id = p_task_id
       FOR UPDATE WAIT 5;
  EXCEPTION
    WHEN NO_DATA_FOUND THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_task_not_found, 'La tarea ' || p_task_id || ' no existe');
    WHEN pkg_tf_errors.e_resource_busy THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_task_locked, 'La tarea ' || p_task_id || ' está siendo modificada por otra sesión');
  END lock_task;

  -- ---------------------------------------------------------------------------
  -- Funciones
  -- ---------------------------------------------------------------------------
  FUNCTION fn_priority_id (p_code IN VARCHAR2) RETURN NUMBER IS
    l_id tf_priority.priority_id%TYPE;
  BEGIN
    SELECT priority_id INTO l_id FROM tf_priority WHERE code = TRIM(p_code);
    RETURN l_id;
  EXCEPTION
    WHEN NO_DATA_FOUND THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_invalid_priority,
        'Prioridad inválida: ' || NVL(p_code, '(vacía)') || '. Valores permitidos: Alta, Media, Baja');
  END fn_priority_id;

  FUNCTION fn_is_overdue (
    p_due_date   IN DATE,
    p_completed  IN NUMBER,
    p_reference  IN DATE DEFAULT NULL
  ) RETURN NUMBER IS
  BEGIN
    IF p_due_date IS NULL OR p_completed = 1 THEN
      RETURN 0;
    END IF;
    RETURN CASE WHEN TRUNC(p_due_date) < TRUNC(NVL(p_reference, SYSDATE)) THEN 1 ELSE 0 END;
  END fn_is_overdue;

  -- ---------------------------------------------------------------------------
  -- Escritura
  -- ---------------------------------------------------------------------------
  PROCEDURE sp_create (
    p_title        IN  VARCHAR2,
    p_description  IN  VARCHAR2,
    p_priority     IN  VARCHAR2,
    p_due_date     IN  DATE,
    p_task_id      OUT NUMBER
  ) IS
  BEGIN
    SAVEPOINT sp_task_create;

    validate_text(p_title, p_description);

    INSERT INTO tf_task (title, description, priority_id, due_date)
    VALUES (TRIM(p_title), TRIM(p_description), fn_priority_id(p_priority), TRUNC(p_due_date))
    RETURNING task_id INTO p_task_id;

    pkg_audit.sp_log('TASK', p_task_id, 'CREATE', 'title=' || TRIM(p_title));

    COMMIT;
  EXCEPTION
    WHEN OTHERS THEN
      ROLLBACK TO sp_task_create;
      pkg_audit.sp_log_error('TASK', NULL, 'CREATE', SQLCODE, SQLERRM);
      RAISE;
  END sp_create;

  PROCEDURE sp_update (
    p_task_id      IN NUMBER,
    p_title        IN VARCHAR2,
    p_description  IN VARCHAR2,
    p_priority     IN VARCHAR2,
    p_due_date     IN DATE,
    p_completed    IN NUMBER DEFAULT NULL
  ) IS
  BEGIN
    SAVEPOINT sp_task_update;

    validate_text(p_title, p_description);
    IF p_completed IS NOT NULL AND p_completed NOT IN (0, 1) THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_invalid_argument, 'completed debe ser 0 o 1');
    END IF;

    lock_task(p_task_id);

    UPDATE tf_task
       SET title        = TRIM(p_title),
           description  = TRIM(p_description),
           priority_id  = fn_priority_id(p_priority),
           due_date     = TRUNC(p_due_date),
           completed    = NVL(p_completed, completed),
           completed_at = CASE
                            WHEN NVL(p_completed, completed) = 0 THEN NULL
                            WHEN completed = 1 THEN completed_at
                            ELSE SYSTIMESTAMP
                          END,
           updated_at   = SYSTIMESTAMP
     WHERE task_id = p_task_id;

    pkg_audit.sp_log('TASK', p_task_id, 'UPDATE', 'title=' || TRIM(p_title) || '; priority=' || p_priority);

    COMMIT;
  EXCEPTION
    WHEN OTHERS THEN
      ROLLBACK TO sp_task_update;
      pkg_audit.sp_log_error('TASK', p_task_id, 'UPDATE', SQLCODE, SQLERRM);
      RAISE;
  END sp_update;

  PROCEDURE sp_toggle (
    p_task_id    IN  NUMBER,
    p_completed  OUT NUMBER
  ) IS
  BEGIN
    SAVEPOINT sp_task_toggle;

    lock_task(p_task_id);

    UPDATE tf_task
       SET completed    = 1 - completed,
           completed_at = CASE WHEN completed = 0 THEN SYSTIMESTAMP END,
           updated_at   = SYSTIMESTAMP
     WHERE task_id = p_task_id
    RETURNING completed INTO p_completed;

    pkg_audit.sp_log('TASK', p_task_id, 'TOGGLE', 'completed=' || p_completed);

    COMMIT;
  EXCEPTION
    WHEN OTHERS THEN
      ROLLBACK TO sp_task_toggle;
      pkg_audit.sp_log_error('TASK', p_task_id, 'TOGGLE', SQLCODE, SQLERRM);
      RAISE;
  END sp_toggle;

  PROCEDURE sp_delete (p_task_id IN NUMBER) IS
  BEGIN
    SAVEPOINT sp_task_delete;

    DELETE FROM tf_task WHERE task_id = p_task_id;

    IF SQL%ROWCOUNT = 0 THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_task_not_found, 'La tarea ' || p_task_id || ' no existe');
    END IF;

    pkg_audit.sp_log('TASK', p_task_id, 'DELETE');

    COMMIT;
  EXCEPTION
    WHEN OTHERS THEN
      ROLLBACK TO sp_task_delete;
      pkg_audit.sp_log_error('TASK', p_task_id, 'DELETE', SQLCODE, SQLERRM);
      RAISE;
  END sp_delete;

  -- ---------------------------------------------------------------------------
  -- Lectura
  -- ---------------------------------------------------------------------------
  PROCEDURE sp_get (
    p_task_id  IN  NUMBER,
    p_cursor   OUT SYS_REFCURSOR
  ) IS
    l_exists NUMBER;
  BEGIN
    SELECT COUNT(*) INTO l_exists FROM tf_task WHERE task_id = p_task_id;
    IF l_exists = 0 THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_task_not_found, 'La tarea ' || p_task_id || ' no existe');
    END IF;

    OPEN p_cursor FOR
      SELECT t.task_id, t.title, t.description, p.code AS priority, t.completed,
             t.due_date, t.created_at, fn_is_overdue(t.due_date, t.completed) AS overdue
        FROM tf_task t
        JOIN tf_priority p ON p.priority_id = t.priority_id
       WHERE t.task_id = p_task_id;
  END sp_get;

  PROCEDURE sp_list (
    p_status     IN     VARCHAR2,
    p_priority   IN     VARCHAR2,
    p_search     IN     VARCHAR2,
    p_sort       IN     VARCHAR2,
    p_page       IN OUT NUMBER,
    p_page_size  IN OUT NUMBER,
    p_total      OUT    NUMBER,
    p_cursor     OUT    SYS_REFCURSOR
  ) IS
    l_status    VARCHAR2(20) := NVL(p_status, 'Todas');
    l_sort      VARCHAR2(20) := NVL(p_sort, 'recent');
    l_prio_id   NUMBER;
    l_search    VARCHAR2(400);
    l_offset    NUMBER;
  BEGIN
    IF l_status NOT IN ('Todas', 'Pendientes', 'Completadas') THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_invalid_filter, 'Estado inválido: ' || l_status);
    END IF;
    IF l_sort NOT IN ('recent', 'oldest', 'priority', 'dueDate') THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_invalid_filter, 'Orden inválido: ' || l_sort);
    END IF;

    p_page := NVL(p_page, 1);
    IF p_page < 1 THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_invalid_pagination, 'La página debe ser mayor o igual a 1');
    END IF;
    -- IN OUT: se normaliza el tamaño de página y se devuelve el valor aplicado
    p_page_size := LEAST(GREATEST(NVL(p_page_size, 10), 1), c_max_page_size);
    l_offset    := (p_page - 1) * p_page_size;

    IF p_priority IS NOT NULL AND p_priority <> 'Todas' THEN
      l_prio_id := fn_priority_id(p_priority);
    END IF;

    IF TRIM(p_search) IS NOT NULL THEN
      l_search := '%' || REPLACE(REPLACE(REPLACE(UPPER(TRIM(p_search)), '\', '\\'), '%', '\%'), '_', '\_') || '%';
    END IF;

    SELECT COUNT(*)
      INTO p_total
      FROM tf_task t
     WHERE (l_status = 'Todas'
            OR (l_status = 'Pendientes'  AND t.completed = 0)
            OR (l_status = 'Completadas' AND t.completed = 1))
       AND (l_prio_id IS NULL OR t.priority_id = l_prio_id)
       AND (l_search IS NULL
            OR UPPER(t.title) LIKE l_search ESCAPE '\'
            OR UPPER(t.description) LIKE l_search ESCAPE '\');

    OPEN p_cursor FOR
      SELECT t.task_id, t.title, t.description, p.code AS priority, t.completed,
             t.due_date, t.created_at, fn_is_overdue(t.due_date, t.completed) AS overdue
        FROM tf_task t
        JOIN tf_priority p ON p.priority_id = t.priority_id
       WHERE (l_status = 'Todas'
              OR (l_status = 'Pendientes'  AND t.completed = 0)
              OR (l_status = 'Completadas' AND t.completed = 1))
         AND (l_prio_id IS NULL OR t.priority_id = l_prio_id)
         AND (l_search IS NULL
              OR UPPER(t.title) LIKE l_search ESCAPE '\'
              OR UPPER(t.description) LIKE l_search ESCAPE '\')
       ORDER BY
             CASE WHEN l_sort = 'oldest'   THEN t.created_at END ASC,
             CASE WHEN l_sort = 'priority' THEN p.sort_order END ASC,
             CASE WHEN l_sort = 'dueDate'  THEN t.due_date   END ASC NULLS LAST,
             t.created_at DESC,
             t.task_id DESC
      OFFSET l_offset ROWS FETCH NEXT p_page_size ROWS ONLY;
  END sp_list;

  PROCEDURE sp_summary (
    p_total      OUT NUMBER,
    p_pending    OUT NUMBER,
    p_completed  OUT NUMBER,
    p_overdue    OUT NUMBER
  ) IS
  BEGIN
    SELECT COUNT(*),
           NVL(SUM(CASE WHEN completed = 0 THEN 1 ELSE 0 END), 0),
           NVL(SUM(CASE WHEN completed = 1 THEN 1 ELSE 0 END), 0),
           NVL(SUM(CASE WHEN completed = 0 AND due_date < TRUNC(SYSDATE) THEN 1 ELSE 0 END), 0)
      INTO p_total, p_pending, p_completed, p_overdue
      FROM tf_task;
  END sp_summary;

END pkg_task;
/
