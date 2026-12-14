#!/bin/bash
# Ejecutado automáticamente por la imagen oficial Oracle 19c al terminar de crear la BD
# (carpeta /opt/oracle/scripts/setup). Crea el esquema TASKFLOW dentro de la PDB.
sqlplus -s / as sysdba @/opt/oracle/scripts/taskflow/01_create_app_user.sql "${ORACLE_PDB:-ORCLPDB1}"
