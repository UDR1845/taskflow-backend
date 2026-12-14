-- =============================================================================
-- TaskFlow - Creación del esquema de aplicación (ejecutar como SYSDBA con SQL*Plus)
-- Uso:  sqlplus / as sysdba @01_create_app_user.sql <PDB>
--       Ej. local: ORCLPDB  |  contenedor Oracle 19c oficial: ORCLPDB1
-- Se ejecuta UNA sola vez. Las migraciones versionadas (migrations/) se ejecutan
-- luego con el usuario TASKFLOW (Flyway o scripts/db-migrate.ps1).
-- =============================================================================
WHENEVER SQLERROR EXIT SQL.SQLCODE
SET VERIFY OFF

ALTER SESSION SET CONTAINER = &1;

DECLARE
  l_count NUMBER;
BEGIN
  SELECT COUNT(*) INTO l_count FROM dba_users WHERE username = 'TASKFLOW';
  IF l_count = 0 THEN
    EXECUTE IMMEDIATE 'CREATE USER taskflow IDENTIFIED BY "TaskFlow2026" '
                   || 'DEFAULT TABLESPACE users TEMPORARY TABLESPACE temp '
                   || 'QUOTA UNLIMITED ON users';
  END IF;
END;
/

GRANT CREATE SESSION, CREATE TABLE, CREATE SEQUENCE, CREATE PROCEDURE,
      CREATE VIEW, CREATE TYPE, CREATE TRIGGER TO taskflow;

EXIT
