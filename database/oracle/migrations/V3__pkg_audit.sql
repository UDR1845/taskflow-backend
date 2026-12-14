-- =============================================================================
-- V3 - PKG_AUDIT: auditoría de operaciones
--   sp_log        participa en la transacción del llamador (si se hace ROLLBACK,
--                 el registro de auditoría también se revierte: no hay "fantasmas").
--   sp_log_error  PRAGMA AUTONOMOUS_TRANSACTION: el error queda registrado aunque
--                 la operación de negocio haga ROLLBACK.
-- =============================================================================
CREATE OR REPLACE PACKAGE pkg_audit AS

  PROCEDURE sp_log (
    p_entity     IN VARCHAR2,
    p_entity_id  IN NUMBER,
    p_action     IN VARCHAR2,
    p_detail     IN VARCHAR2 DEFAULT NULL
  );

  PROCEDURE sp_log_error (
    p_entity      IN VARCHAR2,
    p_entity_id   IN NUMBER,
    p_action      IN VARCHAR2,
    p_error_code  IN NUMBER,
    p_detail      IN VARCHAR2
  );

  FUNCTION fn_count_actions (
    p_entity     IN VARCHAR2,
    p_entity_id  IN NUMBER,
    p_action     IN VARCHAR2 DEFAULT NULL
  ) RETURN NUMBER;

  PROCEDURE sp_list (
    p_entity     IN  VARCHAR2,
    p_entity_id  IN  NUMBER,
    p_cursor     OUT SYS_REFCURSOR
  );

END pkg_audit;
/

CREATE OR REPLACE PACKAGE BODY pkg_audit AS

  PROCEDURE sp_log (
    p_entity     IN VARCHAR2,
    p_entity_id  IN NUMBER,
    p_action     IN VARCHAR2,
    p_detail     IN VARCHAR2 DEFAULT NULL
  ) IS
  BEGIN
    INSERT INTO tf_audit (entity, entity_id, action, detail)
    VALUES (p_entity, p_entity_id, p_action, SUBSTR(p_detail, 1, 4000));
  END sp_log;

  PROCEDURE sp_log_error (
    p_entity      IN VARCHAR2,
    p_entity_id   IN NUMBER,
    p_action      IN VARCHAR2,
    p_error_code  IN NUMBER,
    p_detail      IN VARCHAR2
  ) IS
    PRAGMA AUTONOMOUS_TRANSACTION;
  BEGIN
    INSERT INTO tf_audit (entity, entity_id, action, detail, error_code)
    VALUES (p_entity, p_entity_id, p_action || '_ERROR', SUBSTR(p_detail, 1, 4000), p_error_code);
    COMMIT;
  END sp_log_error;

  FUNCTION fn_count_actions (
    p_entity     IN VARCHAR2,
    p_entity_id  IN NUMBER,
    p_action     IN VARCHAR2 DEFAULT NULL
  ) RETURN NUMBER IS
    l_total NUMBER;
  BEGIN
    SELECT COUNT(*)
      INTO l_total
      FROM tf_audit
     WHERE entity = p_entity
       AND (p_entity_id IS NULL OR entity_id = p_entity_id)
       AND (p_action IS NULL OR action = p_action);
    RETURN l_total;
  END fn_count_actions;

  PROCEDURE sp_list (
    p_entity     IN  VARCHAR2,
    p_entity_id  IN  NUMBER,
    p_cursor     OUT SYS_REFCURSOR
  ) IS
  BEGIN
    OPEN p_cursor FOR
      SELECT audit_id, entity, entity_id, action, detail, error_code, db_user, created_at
        FROM tf_audit
       WHERE entity = p_entity
         AND entity_id = p_entity_id
       ORDER BY created_at DESC, audit_id DESC
       FETCH FIRST 50 ROWS ONLY;
  END sp_list;

END pkg_audit;
/
