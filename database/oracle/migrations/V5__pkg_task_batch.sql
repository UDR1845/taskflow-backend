-- =============================================================================
-- V5 - PKG_TASK_BATCH: procesamiento masivo de alto volumen
--   sp_import           recibe arreglos PL/SQL (array binding desde .NET), los
--                       deja en staging con FORALL y procesa el lote. 1 ida y vuelta.
--   sp_stage_rows       FORALL INSERT hacia TF_TASK_STAGING
--   sp_process_batch    BULK COLLECT ... LIMIT + FORALL ... SAVE EXCEPTIONS,
--                       COMMIT por bloque (cierre transaccional por chunk)
--   sp_purge_completed  depura completadas antiguas con BULK COLLECT + FORALL DELETE
--   sp_batch_errors     filas rechazadas de un lote (SYS_REFCURSOR)
--   fn_batch_status     estado del lote
--   fn_validate_row     regla de validación de una fila de staging (NULL = válida)
-- =============================================================================
CREATE OR REPLACE PACKAGE pkg_task_batch AS

  c_chunk_size CONSTANT PLS_INTEGER := 1000;

  TYPE t_text_tab IS TABLE OF VARCHAR2(4000) INDEX BY PLS_INTEGER;

  FUNCTION fn_batch_status (p_batch_id IN NUMBER) RETURN VARCHAR2;

  FUNCTION fn_validate_row (
    p_title          IN VARCHAR2,
    p_description    IN VARCHAR2,
    p_priority_code  IN VARCHAR2,
    p_due_date_text  IN VARCHAR2
  ) RETURN VARCHAR2;

  PROCEDURE sp_open_batch (
    p_source    IN  VARCHAR2,
    p_batch_id  OUT NUMBER
  );

  PROCEDURE sp_stage_rows (
    p_batch_id      IN NUMBER,
    p_titles        IN t_text_tab,
    p_descriptions  IN t_text_tab,
    p_priorities    IN t_text_tab,
    p_due_dates     IN t_text_tab
  );

  PROCEDURE sp_process_batch (
    p_batch_id  IN  NUMBER,
    p_inserted  OUT NUMBER,
    p_rejected  OUT NUMBER
  );

  PROCEDURE sp_import (
    p_source        IN  VARCHAR2,
    p_titles        IN  t_text_tab,
    p_descriptions  IN  t_text_tab,
    p_priorities    IN  t_text_tab,
    p_due_dates     IN  t_text_tab,
    p_batch_id      OUT NUMBER,
    p_inserted      OUT NUMBER,
    p_rejected      OUT NUMBER
  );

  PROCEDURE sp_purge_completed (
    p_older_than_days  IN  NUMBER,
    p_deleted          OUT NUMBER
  );

  PROCEDURE sp_batch_errors (
    p_batch_id  IN  NUMBER,
    p_cursor    OUT SYS_REFCURSOR
  );

END pkg_task_batch;
/

CREATE OR REPLACE PACKAGE BODY pkg_task_batch AS

  TYPE t_num_tab IS TABLE OF NUMBER INDEX BY PLS_INTEGER;

  TYPE t_task_row IS RECORD (
    staging_id   NUMBER,
    title        VARCHAR2(80 CHAR),
    description  VARCHAR2(300 CHAR),
    priority_id  NUMBER,
    due_date     DATE
  );
  TYPE t_task_tab IS TABLE OF t_task_row INDEX BY PLS_INTEGER;

  -- ---------------------------------------------------------------------------
  FUNCTION fn_batch_status (p_batch_id IN NUMBER) RETURN VARCHAR2 IS
    l_status tf_batch.status%TYPE;
  BEGIN
    SELECT status INTO l_status FROM tf_batch WHERE batch_id = p_batch_id;
    RETURN l_status;
  EXCEPTION
    WHEN NO_DATA_FOUND THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_batch_not_found, 'El lote ' || p_batch_id || ' no existe');
  END fn_batch_status;

  FUNCTION fn_validate_row (
    p_title          IN VARCHAR2,
    p_description    IN VARCHAR2,
    p_priority_code  IN VARCHAR2,
    p_due_date_text  IN VARCHAR2
  ) RETURN VARCHAR2 IS
  BEGIN
    IF TRIM(p_title) IS NULL THEN
      RETURN 'Título obligatorio';
    ELSIF LENGTH(TRIM(p_title)) > 80 THEN
      RETURN 'Título mayor a 80 caracteres';
    ELSIF LENGTH(TRIM(p_description)) > 300 THEN
      RETURN 'Descripción mayor a 300 caracteres';
    ELSIF NVL(TRIM(p_priority_code), '-') NOT IN ('Alta', 'Media', 'Baja') THEN
      RETURN 'Prioridad inválida: ' || SUBSTR(p_priority_code, 1, 20);
    ELSIF p_due_date_text IS NOT NULL
          AND TO_DATE(p_due_date_text DEFAULT NULL ON CONVERSION ERROR, 'YYYY-MM-DD') IS NULL THEN
      RETURN 'Fecha límite inválida (formato YYYY-MM-DD): ' || SUBSTR(p_due_date_text, 1, 20);
    END IF;
    RETURN NULL;
  END fn_validate_row;

  -- ---------------------------------------------------------------------------
  PROCEDURE sp_open_batch (
    p_source    IN  VARCHAR2,
    p_batch_id  OUT NUMBER
  ) IS
  BEGIN
    INSERT INTO tf_batch (source) VALUES (NVL(SUBSTR(p_source, 1, 30), 'API'))
    RETURNING batch_id INTO p_batch_id;
    pkg_audit.sp_log('BATCH', p_batch_id, 'OPEN', 'source=' || p_source);
    COMMIT;
  END sp_open_batch;

  PROCEDURE sp_stage_rows (
    p_batch_id      IN NUMBER,
    p_titles        IN t_text_tab,
    p_descriptions  IN t_text_tab,
    p_priorities    IN t_text_tab,
    p_due_dates     IN t_text_tab
  ) IS
    l_status tf_batch.status%TYPE;
    l_staged PLS_INTEGER;
  BEGIN
    l_status := fn_batch_status(p_batch_id);
    IF l_status <> 'PENDIENTE' THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_batch_already_done,
        'El lote ' || p_batch_id || ' ya fue procesado (' || l_status || ')');
    END IF;
    IF p_titles.COUNT = 0 THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_batch_empty, 'El lote no contiene filas');
    END IF;
    IF p_descriptions.COUNT <> p_titles.COUNT
       OR p_priorities.COUNT <> p_titles.COUNT
       OR p_due_dates.COUNT <> p_titles.COUNT THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_invalid_argument, 'Los arreglos del lote tienen tamaños distintos');
    END IF;

    FORALL i IN INDICES OF p_titles
      INSERT INTO tf_task_staging (batch_id, title, description, priority_code, due_date_text)
      VALUES (p_batch_id,
              SUBSTR(p_titles(i), 1, 400),
              SUBSTR(p_descriptions(i), 1, 1000),
              SUBSTR(p_priorities(i), 1, 20),
              SUBSTR(p_due_dates(i), 1, 20));

    l_staged := SQL%ROWCOUNT;
    UPDATE tf_batch SET total_rows = total_rows + l_staged WHERE batch_id = p_batch_id;
    COMMIT;
  EXCEPTION
    WHEN OTHERS THEN
      ROLLBACK;
      pkg_audit.sp_log_error('BATCH', p_batch_id, 'STAGE', SQLCODE, SQLERRM);
      RAISE;
  END sp_stage_rows;

  PROCEDURE sp_process_batch (
    p_batch_id  IN  NUMBER,
    p_inserted  OUT NUMBER,
    p_rejected  OUT NUMBER
  ) IS
    CURSOR c_rows IS
      SELECT staging_id, title, description, priority_code, due_date_text
        FROM tf_task_staging
       WHERE batch_id = p_batch_id
         AND row_status = 'NUEVO'
       ORDER BY staging_id;

    TYPE t_stage_tab IS TABLE OF c_rows%ROWTYPE INDEX BY PLS_INTEGER;

    l_rows        t_stage_tab;
    l_ok          t_task_tab;
    l_ok_ids      t_num_tab;
    l_bad_ids     t_num_tab;
    l_bad_msgs    t_text_tab;
    l_error       VARCHAR2(400);
    l_status      tf_batch.status%TYPE;
    l_idx         PLS_INTEGER;
  BEGIN
    p_inserted := 0;
    p_rejected := 0;

    -- Toma el lote con bloqueo y lo marca PROCESANDO: otra sesión no puede
    -- procesar el mismo lote en paralelo (idempotencia).
    BEGIN
      SELECT status INTO l_status FROM tf_batch WHERE batch_id = p_batch_id FOR UPDATE;
    EXCEPTION
      WHEN NO_DATA_FOUND THEN
        RAISE_APPLICATION_ERROR(pkg_tf_errors.c_batch_not_found, 'El lote ' || p_batch_id || ' no existe');
    END;
    IF l_status <> 'PENDIENTE' THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_batch_already_done,
        'El lote ' || p_batch_id || ' ya fue procesado (' || l_status || ')');
    END IF;
    UPDATE tf_batch SET status = 'PROCESANDO' WHERE batch_id = p_batch_id;
    COMMIT;

    OPEN c_rows;
    LOOP
      FETCH c_rows BULK COLLECT INTO l_rows LIMIT c_chunk_size;
      EXIT WHEN l_rows.COUNT = 0;

      SAVEPOINT sp_batch_chunk;
      l_ok.DELETE; l_ok_ids.DELETE; l_bad_ids.DELETE; l_bad_msgs.DELETE;

      -- 1) Validación en memoria (sin ida y vuelta por fila)
      FOR i IN 1 .. l_rows.COUNT LOOP
        l_error := fn_validate_row(l_rows(i).title, l_rows(i).description,
                                   l_rows(i).priority_code, l_rows(i).due_date_text);
        IF l_error IS NULL THEN
          l_idx := l_ok.COUNT + 1;
          l_ok(l_idx).staging_id  := l_rows(i).staging_id;
          l_ok(l_idx).title       := TRIM(l_rows(i).title);
          l_ok(l_idx).description := TRIM(l_rows(i).description);
          l_ok(l_idx).priority_id := CASE TRIM(l_rows(i).priority_code)
                                       WHEN 'Alta' THEN 1 WHEN 'Media' THEN 2 ELSE 3 END;
          l_ok(l_idx).due_date    := TO_DATE(l_rows(i).due_date_text, 'YYYY-MM-DD');
        ELSE
          l_idx := l_bad_ids.COUNT + 1;
          l_bad_ids(l_idx)  := l_rows(i).staging_id;
          l_bad_msgs(l_idx) := l_error;
        END IF;
      END LOOP;

      -- 2) Inserción masiva; SAVE EXCEPTIONS aísla filas que fallen en la BD
      BEGIN
        FORALL i IN 1 .. l_ok.COUNT SAVE EXCEPTIONS
          INSERT INTO tf_task (title, description, priority_id, due_date, batch_id)
          VALUES (l_ok(i).title, l_ok(i).description, l_ok(i).priority_id, l_ok(i).due_date, p_batch_id);
      EXCEPTION
        WHEN pkg_tf_errors.e_bulk_errors THEN
          FOR j IN 1 .. SQL%BULK_EXCEPTIONS.COUNT LOOP
            l_idx := SQL%BULK_EXCEPTIONS(j).ERROR_INDEX;
            l_bad_ids(l_bad_ids.COUNT + 1)   := l_ok(l_idx).staging_id;
            l_bad_msgs(l_bad_msgs.COUNT + 1) := SUBSTR(SQLERRM(-SQL%BULK_EXCEPTIONS(j).ERROR_CODE), 1, 400);
            l_ok(l_idx).staging_id := NULL;
          END LOOP;
      END;

      FOR i IN 1 .. l_ok.COUNT LOOP
        IF l_ok(i).staging_id IS NOT NULL THEN
          l_ok_ids(l_ok_ids.COUNT + 1) := l_ok(i).staging_id;
        END IF;
      END LOOP;

      -- 3) Marcado masivo del staging
      FORALL i IN 1 .. l_ok_ids.COUNT
        UPDATE tf_task_staging SET row_status = 'OK' WHERE staging_id = l_ok_ids(i);

      FORALL i IN 1 .. l_bad_ids.COUNT
        UPDATE tf_task_staging
           SET row_status = 'RECHAZADO', error_msg = l_bad_msgs(i)
         WHERE staging_id = l_bad_ids(i);

      p_inserted := p_inserted + l_ok_ids.COUNT;
      p_rejected := p_rejected + l_bad_ids.COUNT;

      UPDATE tf_batch
         SET inserted_rows = p_inserted, rejected_rows = p_rejected
       WHERE batch_id = p_batch_id;

      COMMIT;  -- cierre transaccional por bloque: un fallo no revierte bloques ya confirmados
    END LOOP;
    CLOSE c_rows;

    UPDATE tf_batch
       SET status = 'PROCESADO', processed_at = SYSTIMESTAMP
     WHERE batch_id = p_batch_id;
    pkg_audit.sp_log('BATCH', p_batch_id, 'PROCESS', 'inserted=' || p_inserted || '; rejected=' || p_rejected);
    COMMIT;
  EXCEPTION
    WHEN OTHERS THEN
      IF c_rows%ISOPEN THEN
        CLOSE c_rows;
      END IF;
      ROLLBACK;  -- revierte solo el bloque en curso
      IF SQLCODE NOT IN (pkg_tf_errors.c_batch_not_found, pkg_tf_errors.c_batch_already_done) THEN
        UPDATE tf_batch SET status = 'ERROR', processed_at = SYSTIMESTAMP WHERE batch_id = p_batch_id;
        COMMIT;
      END IF;
      pkg_audit.sp_log_error('BATCH', p_batch_id, 'PROCESS', SQLCODE, SQLERRM);
      RAISE;
  END sp_process_batch;

  PROCEDURE sp_import (
    p_source        IN  VARCHAR2,
    p_titles        IN  t_text_tab,
    p_descriptions  IN  t_text_tab,
    p_priorities    IN  t_text_tab,
    p_due_dates     IN  t_text_tab,
    p_batch_id      OUT NUMBER,
    p_inserted      OUT NUMBER,
    p_rejected      OUT NUMBER
  ) IS
  BEGIN
    IF p_titles.COUNT = 0 THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_batch_empty, 'El lote no contiene filas');
    END IF;
    sp_open_batch(p_source, p_batch_id);
    sp_stage_rows(p_batch_id, p_titles, p_descriptions, p_priorities, p_due_dates);
    sp_process_batch(p_batch_id, p_inserted, p_rejected);
  END sp_import;

  PROCEDURE sp_purge_completed (
    p_older_than_days  IN  NUMBER,
    p_deleted          OUT NUMBER
  ) IS
    CURSOR c_old IS
      SELECT task_id
        FROM tf_task
       WHERE completed = 1
         AND completed_at < SYSTIMESTAMP - NUMTODSINTERVAL(p_older_than_days, 'DAY');
    l_ids t_num_tab;
  BEGIN
    IF p_older_than_days IS NULL OR p_older_than_days < 0 THEN
      RAISE_APPLICATION_ERROR(pkg_tf_errors.c_invalid_argument, 'Los días deben ser un número mayor o igual a 0');
    END IF;

    p_deleted := 0;
    OPEN c_old;
    LOOP
      FETCH c_old BULK COLLECT INTO l_ids LIMIT c_chunk_size;
      EXIT WHEN l_ids.COUNT = 0;

      FORALL i IN 1 .. l_ids.COUNT
        DELETE FROM tf_task WHERE task_id = l_ids(i);

      p_deleted := p_deleted + SQL%ROWCOUNT;
      COMMIT;
    END LOOP;
    CLOSE c_old;

    pkg_audit.sp_log('TASK', NULL, 'PURGE', 'deleted=' || p_deleted || '; days=' || p_older_than_days);
    COMMIT;
  EXCEPTION
    WHEN OTHERS THEN
      IF c_old%ISOPEN THEN
        CLOSE c_old;
      END IF;
      ROLLBACK;
      pkg_audit.sp_log_error('TASK', NULL, 'PURGE', SQLCODE, SQLERRM);
      RAISE;
  END sp_purge_completed;

  PROCEDURE sp_batch_errors (
    p_batch_id  IN  NUMBER,
    p_cursor    OUT SYS_REFCURSOR
  ) IS
    l_status tf_batch.status%TYPE;
  BEGIN
    l_status := fn_batch_status(p_batch_id);  -- valida existencia
    OPEN p_cursor FOR
      SELECT staging_id, title, priority_code, due_date_text, error_msg
        FROM tf_task_staging
       WHERE batch_id = p_batch_id
         AND row_status = 'RECHAZADO'
       ORDER BY staging_id;
  END sp_batch_errors;

END pkg_task_batch;
/
