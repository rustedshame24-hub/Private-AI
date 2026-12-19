#!/bin/bash
# Runs once, only when the postgres-data volume is empty (first start).
# Creates the application database and a dedicated login role so the app
# never connects as the admin superuser (least privilege).
set -euo pipefail

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres \
     -v app_db="$APP_DB_NAME" \
     -v app_user="$APP_DB_USER" \
     -v app_password="$APP_DB_PASSWORD" <<'EOSQL'
CREATE ROLE :"app_user" WITH LOGIN PASSWORD :'app_password';
CREATE DATABASE :"app_db" OWNER :"app_user";
REVOKE ALL ON DATABASE :"app_db" FROM PUBLIC;
EOSQL

echo "Created database '$APP_DB_NAME' owned by role '$APP_DB_USER'."
