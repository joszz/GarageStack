#!/bin/bash
set -e

# Ensure volume subdirectories exist on a fresh mount
mkdir -p /data/db/postgres /data/db/mosquitto /data/logs /data/dataprotection /data/api /data/worker /data/themes

# Runs a command as the postgres account. supervisord drops privileges for the services
# themselves (user= in supervisord.conf); this covers the setup steps below.
as_postgres() {
    setpriv --reuid=postgres --regid=postgres --init-groups "$@"
}

PGDATA="/data/db/postgres"
POSTGRES_DB="${POSTGRES_DB:-garagestack}"
POSTGRES_USER="${POSTGRES_USER:-garagestack}"
SAIC_USER="${SAIC_USER:?SAIC_USER environment variable is required}"
SAIC_PASSWORD="${SAIC_PASSWORD:?SAIC_PASSWORD environment variable is required}"

# Derives SAIC_REST_URI from SAIC_REGION for known regions (unless already set) so
# the SAIC gateway hits the right API endpoint -- see the script for details.
# shellcheck source=docker/resolve-saic-rest-uri.sh
. /resolve-saic-rest-uri.sh

# Auto-generate POSTGRES_PASSWORD on first run and persist it so subsequent
# restarts use the same password as the already-initialised database cluster.
if [ -z "${POSTGRES_PASSWORD:-}" ]; then
    if [ -f "/data/.postgres_password" ]; then
        POSTGRES_PASSWORD="$(cat /data/.postgres_password)"
    else
        POSTGRES_PASSWORD="$(openssl rand -hex 32)"
        echo "${POSTGRES_PASSWORD}" > /data/.postgres_password
        chmod 600 /data/.postgres_password
        echo "[garagestack] POSTGRES_PASSWORD not set -- auto-generated and saved to /data/.postgres_password"
    fi
fi

# Dedicated internal MQTT broker credentials -- decoupled from SAIC account credentials
# so a LAN-exposed broker does not leak the user's cloud account password.
MQTT_BROKER_USERNAME="${MQTT_BROKER_USERNAME:-garagestack}"
if [ -z "${MQTT_BROKER_PASSWORD:-}" ]; then
    MQTT_BROKER_PASSWORD="$(openssl rand -hex 32)"
fi

# The .NET services read the template's variables (OIDC_AUTHORITY, WIDGET_API_KEY, ...) under
# the names the template uses (src/GarageStack.Core/Configuration/EnvironmentAliases.cs), and
# treat an empty one as "use the default". Only what this container derives is set here, under
# each setting's own key, which wins over the template's variable of the same meaning.

# Derived connection string for .NET services
export ConnectionStrings__DefaultConnection="Host=127.0.0.1;Port=5432;Database=${POSTGRES_DB};Username=${POSTGRES_USER};Password=${POSTGRES_PASSWORD}"

# Internal MQTT (Mosquitto runs in this container)
export Mqtt__Host="127.0.0.1"
export Mqtt__Port="1883"
export Mqtt__Username="${MQTT_BROKER_USERNAME}"
export Mqtt__Password="${MQTT_BROKER_PASSWORD}"
export MQTT_URI="tcp://127.0.0.1:1883"
export MQTT_USER="${MQTT_BROKER_USERNAME}"
export MQTT_PASSWORD="${MQTT_BROKER_PASSWORD}"

# auto marks the session cookie Secure whenever the browser uses HTTPS (also behind a
# TLS-terminating proxy) and keeps plain-HTTP LAN installs working.
export Auth__CookieSecure="${AUTH_COOKIE_SECURE:-auto}"

# CORS: the URL users open in their browser
export Cors__Origins__0="${CORS_ORIGIN:-http://localhost:8080}"

# .NET API listens on an internal port; nginx proxies port 80 to it
export ASPNETCORE_URLS="http://127.0.0.1:9000"

# /app/api/logs, /app/api/keys, and /app/worker/logs are symlinked (in the Dockerfile) into
# these /data paths, so the non-root API/Worker processes need write access here. Volume
# contents may be root-owned from an image built before these processes dropped root, or
# from a fresh named volume Docker always creates as root -- reclaim them on every start.
chown -R appuser:appuser /data/api /data/worker /data/dataprotection

# Generate Mosquitto password and ACL files: the internal broker login above, plus the optional
# Home Assistant login (HA_MQTT_USERNAME / HA_MQTT_PASSWORD, see documentation/HOME_ASSISTANT.md).
# Mosquitto 2.x refuses to load password/ACL files unless they are owned by
# the user it runs as (it checks the literal "mosquitto" account via getpwnam,
# not the process's actual uid) -- supervisord runs the broker as that user.
MQTT_BROKER_USERNAME="${MQTT_BROKER_USERNAME}" MQTT_BROKER_PASSWORD="${MQTT_BROKER_PASSWORD}" \
    sh /mosquitto-auth.sh /etc/mosquitto/conf.d
chown mosquitto:mosquitto /data/db/mosquitto

# ── PostgreSQL initialisation ──────────────────────────────────────────────────
# Guard on a dedicated marker file rather than PG_VERSION so we can recover
# from a partial initialisation: a container that crashed after initdb wrote
# PG_VERSION but before CREATE ROLE executed leaves the cluster without the
# garagestack role, causing 28P01 ("password authentication failed") on every
# subsequent start because Postgres hides role-not-found behind that error code.
DB_INIT_MARKER="/data/.db_initialized"

if [ ! -f "$DB_INIT_MARKER" ]; then
    if [ ! -f "$PGDATA/PG_VERSION" ]; then
        echo "[garagestack] Initialising PostgreSQL data directory..."
        chown -R postgres:postgres /data/db/postgres /data/logs
        # Only this script (as the postgres OS user) uses the socket, and the .NET services connect
        # over TCP with their password, so nothing else in the container gets into the database.
        as_postgres /usr/lib/postgresql/18/bin/initdb \
            -D "$PGDATA" --auth-host=scram-sha-256 --auth-local=peer -E UTF8 --locale=C
    else
        echo "[garagestack] Resuming PostgreSQL setup (partial initialisation detected)..."
        chown -R postgres:postgres /data/db/postgres /data/logs
    fi

    as_postgres /usr/lib/postgresql/18/bin/pg_ctl -D "$PGDATA" \
        -l /data/logs/postgres-init.log start -w

    # PostgreSQL has no IF NOT EXISTS for roles or databases, so each CREATE is generated only
    # when the catalog lacks the object and run through \gexec. That keeps a rerun after a
    # partial init idempotent. ALTER ROLE ensures the password matches .postgres_password even
    # when the role already existed from a prior partial run with a different password.
    as_postgres psql -v ON_ERROR_STOP=1 \
        -v pguser="${POSTGRES_USER}" \
        -v pgpassword="${POSTGRES_PASSWORD}" \
        -v pgdb="${POSTGRES_DB}" <<-'EOSQL'
        SELECT format('CREATE ROLE %I WITH LOGIN PASSWORD %L', :'pguser', :'pgpassword')
        WHERE NOT EXISTS (SELECT FROM pg_roles WHERE rolname = :'pguser') \gexec
        ALTER ROLE :"pguser" WITH PASSWORD :'pgpassword';
        SELECT format('CREATE DATABASE %I OWNER %I', :'pgdb', :'pguser')
        WHERE NOT EXISTS (SELECT FROM pg_database WHERE datname = :'pgdb') \gexec
        GRANT ALL PRIVILEGES ON DATABASE :"pgdb" TO :"pguser";
EOSQL

    as_postgres /usr/lib/postgresql/18/bin/pg_ctl -D "$PGDATA" stop -w
    touch "$DB_INIT_MARKER"
    echo "[garagestack] PostgreSQL initialised."
fi

chown -R postgres:postgres /data/db/postgres /data/logs

# Volumes initialised before v0.11.0 trusted every local socket connection, so any process in the
# container (the third-party gateway included) could open a superuser session, and used md5 over
# TCP, which PostgreSQL 18 deprecates. initdb's md5 choice also set password_encryption = md5, so
# the role's password is stored as an MD5 hash that SCRAM cannot check. It is hashed again as SCRAM
# first (the plaintext is POSTGRES_PASSWORD, which the services connect with), and only then are
# initdb's own default lines switched over. Runs once: afterwards nothing matches.
if grep -Eq '^(local[[:space:]].*[[:space:]]trust|host[[:space:]].*[[:space:]]md5)[[:space:]]*$' "$PGDATA/pg_hba.conf"; then
    echo "[garagestack] Moving PostgreSQL authentication to peer (socket) and scram-sha-256 (TCP)..."
    as_postgres /usr/lib/postgresql/18/bin/pg_ctl -D "$PGDATA" \
        -l /data/logs/postgres-init.log start -w
    as_postgres psql -v ON_ERROR_STOP=1 \
        -v pguser="${POSTGRES_USER}" \
        -v pgpassword="${POSTGRES_PASSWORD}" <<-'EOSQL'
        SET password_encryption = 'scram-sha-256';
        ALTER ROLE :"pguser" WITH PASSWORD :'pgpassword';
EOSQL
    as_postgres /usr/lib/postgresql/18/bin/pg_ctl -D "$PGDATA" stop -w

    sed -i -E 's/^password_encryption = md5\b/password_encryption = scram-sha-256/' "$PGDATA/postgresql.conf"
    sed -i -E \
        -e 's/^(local[[:space:]].*[[:space:]])trust[[:space:]]*$/\1peer/' \
        -e 's/^(host[[:space:]].*[[:space:]])md5[[:space:]]*$/\1scram-sha-256/' \
        "$PGDATA/pg_hba.conf"
    echo "[garagestack] PostgreSQL authentication tightened."
fi

echo "[garagestack] Starting all services via supervisord..."
exec /usr/local/bin/supervisord -n -c /etc/supervisor/supervisord.conf
