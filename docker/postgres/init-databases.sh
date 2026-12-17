#!/bin/sh
(
    set -eu
    psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<'SQL'
\getenv identity_password IDENTITY_DB_PASSWORD
\getenv journeys_password JOURNEYS_DB_PASSWORD
\getenv rewards_password REWARDS_DB_PASSWORD

CREATE ROLE identity_app LOGIN PASSWORD :'identity_password';
CREATE ROLE journeys_app LOGIN PASSWORD :'journeys_password';
CREATE ROLE rewards_app LOGIN PASSWORD :'rewards_password';

CREATE DATABASE identity_db OWNER identity_app;
CREATE DATABASE journey_db OWNER journeys_app;
CREATE DATABASE rewards_db OWNER rewards_app;

REVOKE ALL ON DATABASE identity_db, journey_db, rewards_db FROM PUBLIC;
GRANT CONNECT ON DATABASE identity_db TO identity_app;
GRANT CONNECT ON DATABASE journey_db TO journeys_app;
GRANT CONNECT ON DATABASE rewards_db TO rewards_app;
SQL
)
