#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ -f .env ]]; then
  source ./.env
fi
: "${ORDERFLOW_DB_PASSWORD:?Once .env dosyasını .env.example örneğinden oluşturun.}"
psql --no-psqlrc --set=ON_ERROR_STOP=1 --set=db_password="$ORDERFLOW_DB_PASSWORD" \
  --host 127.0.0.1 --dbname postgres <<'SQL'
SELECT format('CREATE ROLE orderflow LOGIN PASSWORD %L', :'db_password')
WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'orderflow')
\gexec
SELECT 'CREATE DATABASE fulfillment_desk OWNER orderflow'
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'fulfillment_desk')
\gexec
SELECT 'CREATE DATABASE fulfillment_warehouse OWNER orderflow'
WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = 'fulfillment_warehouse')
\gexec
SQL
