#!/bin/bash
set -euo pipefail
prefix=${DbPrefix:-}
if [[ -z "$prefix" ]]; then
    if [[ "${Demo,,}" == true ]]; then prefix=NetHubDemo36_v2_; else prefix=NetHub36_v1_; fi
fi
[[ "$prefix" =~ ^[A-Za-z0-9_]{1,100}$ ]] || { echo "Invalid DB_PREFIX" >&2; exit 1; }

for service in Identity Computer Session Food Billing; do
    db="${prefix}${service}"
    password="${!service}"
    # Only allow generated characters, including when the operator supplies a custom .env.
    [[ "$password" =~ ^[a-zA-Z0-9_+-]{24,100}$ ]] || { echo "Invalid password for $service" >&2; exit 1; }
    /opt/mssql-tools18/bin/sqlcmd -S sql -U sa -C -b -x <<SQL
IF DB_ID(N'$db') IS NULL CREATE DATABASE [$db];
GO
IF SUSER_ID(N'$db') IS NULL
    CREATE LOGIN [$db] WITH PASSWORD = '$password', DEFAULT_DATABASE = [$db];
GO
USE [$db];
GO
IF USER_ID(N'$db') IS NULL CREATE USER [$db] FOR LOGIN [$db] WITH DEFAULT_SCHEMA = dbo;
GRANT CREATE TABLE TO [$db];
GRANT ALTER, REFERENCES, SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO [$db];
GO
SQL
    SQLCMDPASSWORD="$password" /opt/mssql-tools18/bin/sqlcmd -S sql -C -b -U "$db" -d "$db" -Q "SELECT DB_NAME()"
done
