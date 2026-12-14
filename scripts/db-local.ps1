<#
.SYNOPSIS
  Administra la BD TaskFlow en una instancia Oracle 19c local (sin Docker), usando SQL*Plus.

.EXAMPLE
  .\scripts\db-local.ps1 -Action setup     # crea el usuario TASKFLOW en la PDB (como SYSDBA)
  .\scripts\db-local.ps1 -Action migrate   # aplica migrations/V*.sql en orden
  .\scripts\db-local.ps1 -Action test      # ejecuta las pruebas PL/SQL
  .\scripts\db-local.ps1 -Action reset     # elimina y recrea el esquema, luego migra
  .\scripts\db-local.ps1 -Action info      # muestra la cadena de conexion para la API
#>
param(
    [ValidateSet('setup', 'migrate', 'test', 'reset', 'info')]
    [string]$Action = 'migrate',
    [string]$OracleHome = $env:ORACLE_HOME,
    [string]$Sid = 'orcl',
    [string]$Pdb = 'ORCLPDB',
    # Nombre del servicio de la PDB. Si se omite, se detecta (PDB + db_domain).
    [string]$Service,
    [string]$HostPort = 'localhost:1521',
    [string]$AppPassword = 'TaskFlow2026'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$oracleDir = Join-Path $root 'database\oracle'

if (-not $OracleHome) {
    $OracleHome = (Get-ItemProperty 'HKLM:\SOFTWARE\Oracle\KEY_OraDB19Home1' -ErrorAction SilentlyContinue).ORACLE_HOME
}
if (-not $OracleHome) { throw 'No se encontro ORACLE_HOME. Use -OracleHome <ruta>.' }

$sqlplus = Join-Path $OracleHome 'bin\sqlplus.exe'
$env:ORACLE_HOME = $OracleHome
$env:ORACLE_SID = $Sid
$env:NLS_LANG = 'AMERICAN_AMERICA.AL32UTF8'

function Invoke-SqlPlus([string]$connect, [string]$script, [string[]]$scriptArgs = @()) {
    & $sqlplus -S -L $connect "@$script" @scriptArgs
    if ($LASTEXITCODE -ne 0) { throw "SQL*Plus termino con codigo $LASTEXITCODE ejecutando $script" }
}

function New-TempSql([string]$name, [string[]]$lines) {
    $path = Join-Path $env:TEMP "taskflow_$name.sql"
    $lines | Set-Content -Path $path -Encoding ASCII
    return $path
}

function Get-ServiceName {
    if ($Service) { return $Service }
    $query = New-TempSql 'domain' @(
        'SET HEADING OFF FEEDBACK OFF PAGESIZE 0',
        "SELECT NVL(value, '-') FROM v`$parameter WHERE name = 'db_domain';",
        'EXIT'
    )
    $domain = (& $sqlplus -S -L '/ as sysdba' "@$query" | Where-Object { $_.Trim() } | Select-Object -First 1).Trim()
    if ($domain -and $domain -ne '-') { return "$Pdb.$domain".ToLower() }
    return $Pdb.ToLower()
}

$serviceName = Get-ServiceName
$appConnect = "taskflow/$AppPassword@//$HostPort/$serviceName"

function Invoke-Migrations {
    $migrations = Get-ChildItem (Join-Path $oracleDir 'migrations') -Filter 'V*__*.sql' |
        Sort-Object { [int]($_.BaseName -replace '^V(\d+)__.*$', '$1') }
    foreach ($file in $migrations) {
        Write-Host "==> $($file.Name)" -ForegroundColor Cyan
        $wrapper = New-TempSql $file.BaseName @(
            'WHENEVER SQLERROR EXIT SQL.SQLCODE',
            'SET DEFINE OFF',
            'SET SQLBLANKLINES ON',
            "@`"$($file.FullName)`"",
            'EXIT'
        )
        Invoke-SqlPlus $appConnect $wrapper
    }
    $check = New-TempSql 'check' @(
        'WHENEVER SQLERROR EXIT FAILURE',
        'SET HEADING OFF FEEDBACK OFF PAGESIZE 100 LINESIZE 200',
        "SELECT RPAD(object_type, 14) || object_name || ' ' || status FROM user_objects WHERE object_type IN ('PACKAGE','PACKAGE BODY','TABLE') ORDER BY object_type, object_name;",
        "SELECT name || ' ' || type || ' L' || line || ': ' || text FROM user_errors ORDER BY name, sequence;",
        "DECLARE n NUMBER; BEGIN SELECT COUNT(*) INTO n FROM user_objects WHERE status <> 'VALID'; IF n > 0 THEN RAISE_APPLICATION_ERROR(-20999, n || ' objetos invalidos'); END IF; END;",
        '/',
        'EXIT'
    )
    Invoke-SqlPlus $appConnect $check
}

switch ($Action) {
    'setup' {
        Invoke-SqlPlus '/ as sysdba' (Join-Path $oracleDir 'init\01_create_app_user.sql') @($Pdb)
        # La PDB queda abierta automaticamente al reiniciar la instancia
        $save = New-TempSql 'savestate' @("ALTER PLUGGABLE DATABASE $Pdb SAVE STATE;", 'EXIT')
        Invoke-SqlPlus '/ as sysdba' $save
        Write-Host "Usuario TASKFLOW listo en $Pdb (servicio $serviceName)" -ForegroundColor Green
    }
    'reset' {
        $drop = New-TempSql 'drop' @(
            "ALTER SESSION SET CONTAINER = $Pdb;",
            'BEGIN EXECUTE IMMEDIATE ''DROP USER taskflow CASCADE''; EXCEPTION WHEN OTHERS THEN IF SQLCODE <> -1918 THEN RAISE; END IF; END;',
            '/',
            'EXIT'
        )
        Invoke-SqlPlus '/ as sysdba' $drop
        Invoke-SqlPlus '/ as sysdba' (Join-Path $oracleDir 'init\01_create_app_user.sql') @($Pdb)
        Invoke-Migrations
    }
    'migrate' { Invoke-Migrations }
    'test' { Invoke-SqlPlus $appConnect (Join-Path $oracleDir 'tests\test_taskflow.sql') }
    'info' {
        Write-Host "Servicio PDB : $serviceName"
        Write-Host "TASKFLOW_DB  : User Id=taskflow;Password=$AppPassword;Data Source=//$HostPort/$serviceName"
    }
}
