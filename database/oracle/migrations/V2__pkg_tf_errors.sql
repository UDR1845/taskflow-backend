-- =============================================================================
-- V2 - Contrato de errores de TaskFlow
-- Todos los packages lanzan RAISE_APPLICATION_ERROR con estos códigos. La API
-- traduce cada código a un estado HTTP (ver Access/Errors/OracleErrorMapper.cs),
-- de modo que la aplicación no depende del texto de los mensajes.
--   -20001..-20009  errores de validación / negocio de tareas
--   -20010..-20019  errores de procesos batch
--   -20099          error inesperado
-- =============================================================================
CREATE OR REPLACE PACKAGE pkg_tf_errors AS

  c_task_not_found      CONSTANT PLS_INTEGER := -20001;  -- HTTP 404
  c_title_required      CONSTANT PLS_INTEGER := -20002;  -- HTTP 400
  c_invalid_priority    CONSTANT PLS_INTEGER := -20003;  -- HTTP 400
  c_invalid_pagination  CONSTANT PLS_INTEGER := -20004;  -- HTTP 400
  c_invalid_filter      CONSTANT PLS_INTEGER := -20005;  -- HTTP 400
  c_value_too_long      CONSTANT PLS_INTEGER := -20006;  -- HTTP 400
  c_task_locked         CONSTANT PLS_INTEGER := -20007;  -- HTTP 409
  c_invalid_argument    CONSTANT PLS_INTEGER := -20008;  -- HTTP 400
  c_batch_not_found     CONSTANT PLS_INTEGER := -20010;  -- HTTP 404
  c_batch_already_done  CONSTANT PLS_INTEGER := -20011;  -- HTTP 409
  c_batch_empty         CONSTANT PLS_INTEGER := -20012;  -- HTTP 400
  c_unexpected          CONSTANT PLS_INTEGER := -20099;  -- HTTP 500

  e_task_not_found     EXCEPTION;
  PRAGMA EXCEPTION_INIT(e_task_not_found, -20001);

  e_batch_not_found    EXCEPTION;
  PRAGMA EXCEPTION_INIT(e_batch_not_found, -20010);

  -- ORA-30006: recurso ocupado (SELECT ... FOR UPDATE WAIT n expiró)
  e_resource_busy      EXCEPTION;
  PRAGMA EXCEPTION_INIT(e_resource_busy, -30006);

  -- ORA-24381: errores en FORALL ... SAVE EXCEPTIONS
  e_bulk_errors        EXCEPTION;
  PRAGMA EXCEPTION_INIT(e_bulk_errors, -24381);

END pkg_tf_errors;
/
