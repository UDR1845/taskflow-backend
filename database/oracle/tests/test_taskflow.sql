-- =============================================================================
-- Pruebas PL/SQL de TaskFlow (ejecutables con SQL*Plus como TASKFLOW)
--   sqlplus taskflow/TaskFlow2026@//localhost:1521/ORCLPDB @tests/test_taskflow.sql
-- Cada caso imprime PASS/FAIL; al final, si hubo fallos, el script termina con
-- código de salida distinto de 0 (lo usa el pipeline CI).
-- Las pruebas usan el prefijo '__TEST__' y limpian sus datos al terminar.
-- =============================================================================
SET SERVEROUTPUT ON SIZE UNLIMITED
SET FEEDBACK OFF
SET SQLBLANKLINES ON
SET DEFINE OFF
WHENEVER SQLERROR EXIT FAILURE

DECLARE
  g_pass  PLS_INTEGER := 0;
  g_fail  PLS_INTEGER := 0;
  l_id    NUMBER;
  l_id2   NUMBER;
  l_num   NUMBER;
  l_txt   VARCHAR2(400);
  l_cur   SYS_REFCURSOR;
  l_page  NUMBER;
  l_size  NUMBER;
  l_total NUMBER;
  l_pend  NUMBER;
  l_comp  NUMBER;
  l_over  NUMBER;
  l_batch NUMBER;
  l_ins   NUMBER;
  l_rej   NUMBER;
  l_titles pkg_task_batch.t_text_tab;
  l_descs  pkg_task_batch.t_text_tab;
  l_prios  pkg_task_batch.t_text_tab;
  l_dues   pkg_task_batch.t_text_tab;

  PROCEDURE ok (p_name VARCHAR2, p_cond BOOLEAN) IS
  BEGIN
    IF p_cond THEN
      g_pass := g_pass + 1;
      DBMS_OUTPUT.PUT_LINE('PASS  ' || p_name);
    ELSE
      g_fail := g_fail + 1;
      DBMS_OUTPUT.PUT_LINE('FAIL  ' || p_name);
    END IF;
  END ok;

  FUNCTION count_tasks (p_title VARCHAR2) RETURN NUMBER IS
    l_c NUMBER;
  BEGIN
    SELECT COUNT(*) INTO l_c FROM tf_task WHERE title = p_title;
    RETURN l_c;
  END count_tasks;

BEGIN
  DELETE FROM tf_task WHERE title LIKE '\_\_TEST\_\_%' ESCAPE '\';
  COMMIT;

  -- ---------------------------------------------------------------- funciones
  ok('fn_priority_id devuelve 1 para Alta', pkg_task.fn_priority_id('Alta') = 1);
  ok('fn_is_overdue = 1 si venció y está pendiente',
     pkg_task.fn_is_overdue(DATE '2020-01-01', 0, DATE '2020-01-02') = 1);
  ok('fn_is_overdue = 0 si está completada',
     pkg_task.fn_is_overdue(DATE '2020-01-01', 1, DATE '2020-01-02') = 0);
  ok('fn_is_overdue = 0 el mismo día límite',
     pkg_task.fn_is_overdue(DATE '2020-01-02', 0, DATE '2020-01-02') = 0);
  ok('fn_validate_row acepta fila válida',
     pkg_task_batch.fn_validate_row('x', NULL, 'Media', '2026-12-31') IS NULL);
  ok('fn_validate_row rechaza fecha inválida',
     pkg_task_batch.fn_validate_row('x', NULL, 'Media', '31/12/2026') IS NOT NULL);

  BEGIN
    l_num := pkg_task.fn_priority_id('Urgente');
    ok('fn_priority_id rechaza prioridad inválida', FALSE);
  EXCEPTION WHEN OTHERS THEN
    ok('fn_priority_id rechaza prioridad inválida (-20003)', SQLCODE = -20003);
  END;

  -- ---------------------------------------------------------------- CRUD
  pkg_task.sp_create('__TEST__ crear', 'desc', 'Alta', DATE '2030-01-01', l_id);
  ok('sp_create devuelve id', l_id IS NOT NULL);
  ok('sp_create registra auditoría', pkg_audit.fn_count_actions('TASK', l_id, 'CREATE') = 1);

  pkg_task.sp_update(l_id, '__TEST__ editada', 'nueva', 'Baja', NULL, NULL);
  ok('sp_update cambia el título', count_tasks('__TEST__ editada') = 1);

  pkg_task.sp_toggle(l_id, l_num);
  ok('sp_toggle marca como completada', l_num = 1);
  pkg_task.sp_toggle(l_id, l_num);
  ok('sp_toggle vuelve a pendiente', l_num = 0);

  -- ---------------------------------------------------------------- bordes y ROLLBACK
  BEGIN
    pkg_task.sp_create('   ', NULL, 'Media', NULL, l_id2);
    ok('título vacío rechazado', FALSE);
  EXCEPTION WHEN OTHERS THEN
    ok('título vacío rechazado (-20002)', SQLCODE = -20002);
  END;

  BEGIN
    pkg_task.sp_create('__TEST__ ' || RPAD('x', 90, 'x'), NULL, 'Media', NULL, l_id2);
    ok('título > 80 rechazado', FALSE);
  EXCEPTION WHEN OTHERS THEN
    ok('título > 80 rechazado (-20006)', SQLCODE = -20006);
  END;

  BEGIN
    pkg_task.sp_update(l_id, '__TEST__ no debe guardarse', 'x', 'Urgente', NULL, NULL);
    ok('ROLLBACK en update con prioridad inválida', FALSE);
  EXCEPTION WHEN OTHERS THEN
    ok('ROLLBACK en update: error -20003', SQLCODE = -20003);
    ok('ROLLBACK en update: título original intacto',
       count_tasks('__TEST__ editada') = 1 AND count_tasks('__TEST__ no debe guardarse') = 0);
    ok('ROLLBACK en update: sin auditoría UPDATE extra',
       pkg_audit.fn_count_actions('TASK', l_id, 'UPDATE') = 1);
    ok('ROLLBACK en update: error auditado (transacción autónoma)',
       pkg_audit.fn_count_actions('TASK', l_id, 'UPDATE_ERROR') >= 1);
  END;

  BEGIN
    pkg_task.sp_delete(-1);
    ok('delete inexistente', FALSE);
  EXCEPTION WHEN OTHERS THEN
    ok('delete inexistente (-20001)', SQLCODE = -20001);
  END;

  -- ---------------------------------------------------------------- paginación
  l_page := 1; l_size := 500;
  pkg_task.sp_list('Todas', 'Todas', '__TEST__', 'recent', l_page, l_size, l_total, l_cur);
  CLOSE l_cur;
  ok('sp_list IN OUT recorta page_size a 100', l_size = 100);
  ok('sp_list filtra por búsqueda', l_total = 1);

  BEGIN
    l_page := 0; l_size := 10;
    pkg_task.sp_list('Todas', NULL, NULL, 'recent', l_page, l_size, l_total, l_cur);
    ok('página 0 rechazada', FALSE);
  EXCEPTION WHEN OTHERS THEN
    ok('página 0 rechazada (-20004)', SQLCODE = -20004);
  END;

  BEGIN
    l_page := 1; l_size := 10;
    pkg_task.sp_list('Archivadas', NULL, NULL, 'recent', l_page, l_size, l_total, l_cur);
    ok('estado inválido rechazado', FALSE);
  EXCEPTION WHEN OTHERS THEN
    ok('estado inválido rechazado (-20005)', SQLCODE = -20005);
  END;

  pkg_task.sp_summary(l_total, l_pend, l_comp, l_over);
  ok('sp_summary total = pendientes + completadas', l_total = l_pend + l_comp);

  -- ---------------------------------------------------------------- batch masivo
  FOR i IN 1 .. 2500 LOOP
    l_titles(i) := '__TEST__ lote ' || i;
    l_descs(i)  := 'carga masiva';
    l_prios(i)  := CASE MOD(i, 3) WHEN 0 THEN 'Alta' WHEN 1 THEN 'Media' ELSE 'Baja' END;
    l_dues(i)   := TO_CHAR(DATE '2030-01-01' + MOD(i, 60), 'YYYY-MM-DD');
  END LOOP;
  l_prios(10) := 'Urgente';     -- fila inválida
  l_titles(20) := NULL;         -- fila inválida
  l_dues(30) := '2030-13-45';   -- fila inválida

  pkg_task_batch.sp_import('TEST', l_titles, l_descs, l_prios, l_dues, l_batch, l_ins, l_rej);
  ok('sp_import inserta las filas válidas (2497)', l_ins = 2497);
  ok('sp_import rechaza las filas inválidas (3)', l_rej = 3);
  ok('fn_batch_status = PROCESADO', pkg_task_batch.fn_batch_status(l_batch) = 'PROCESADO');

  BEGIN
    pkg_task_batch.sp_process_batch(l_batch, l_ins, l_rej);
    ok('reprocesar lote rechazado', FALSE);
  EXCEPTION WHEN OTHERS THEN
    ok('reprocesar lote rechazado (-20011)', SQLCODE = -20011);
  END;

  BEGIN
    pkg_task_batch.sp_purge_completed(-1, l_num);
    ok('purga con días negativos rechazada', FALSE);
  EXCEPTION WHEN OTHERS THEN
    ok('purga con días negativos rechazada (-20008)', SQLCODE = -20008);
  END;

  -- ---------------------------------------------------------------- limpieza
  pkg_task.sp_delete(l_id);
  DELETE FROM tf_task WHERE title LIKE '\_\_TEST\_\_%' ESCAPE '\';
  DELETE FROM tf_batch WHERE batch_id = l_batch;
  COMMIT;

  DBMS_OUTPUT.PUT_LINE('------------------------------------------');
  DBMS_OUTPUT.PUT_LINE('Resultado: ' || g_pass || ' PASS, ' || g_fail || ' FAIL');

  IF g_fail > 0 THEN
    RAISE_APPLICATION_ERROR(-20999, g_fail || ' prueba(s) PL/SQL fallaron');
  END IF;
END;
/

EXIT SUCCESS
