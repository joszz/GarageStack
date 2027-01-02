# GarageStack -- All-in-One Container

Single container that bundles every GarageStack service. Designed for Unraid and similar NAS/homelab environments where running multiple containers is inconvenient.

The image is published for `linux/amd64` and `linux/arm64`, so it also runs natively on a Raspberry Pi 4 or 5 with a 64-bit OS and on Apple Silicon; Docker pulls the matching one. Preview builds of a pull request are amd64 only, see [PREVIEW_BUILDS.md](../../documentation/PREVIEW_BUILDS.md).

## What runs inside

| Process | Role |
|---------|------|
| **nginx** | Serves the Vue SPA on port 80; proxies `/api/` and `/hubs/` to the .NET API |
| **GarageStack.Api** | ASP.NET Core REST API (localhost:9000, not directly exposed) |
| **GarageStack.Worker** | .NET background service -- stores the gateway's telemetry, saves trips, sends push notifications, runs climate schedules, pre-caches map overlays and keeps the database tidy |
| **PostgreSQL 18** | Embedded database (localhost:5432, not directly exposed) |
| **Mosquitto** | MQTT broker on port 1883 with username/password auth and ACL |
| **SAIC MQTT Gateway** | Python 3.14 service that polls the MG iSmart cloud and publishes telemetry to Mosquitto. Copied from the official `saicismartapi/saic-python-mqtt-gateway` image. |

All processes are managed by **supervisord**. Each service starts in priority order and first waits for what it needs: the gateway for Mosquitto, the API for PostgreSQL, and the Worker for PostgreSQL and the API (the `wait-for-*.sh` scripts poll until each one answers).

## Port layout

| Container port | Purpose | Expose? |
|---------------|---------|---------|
| **80** | Web UI (nginx) | Yes -- map to your chosen host port (default 8080) |
| **1883** | MQTT broker | Optional -- only needed for external MQTT clients such as [Home Assistant](../../documentation/HOME_ASSISTANT.md); keep closed unless needed |

## Persistent data

Mount a single volume at `/data`. The container creates the following layout inside it automatically:

```
/data/
  db/
    postgres/     PostgreSQL data directory
    mosquitto/    Mosquitto retained messages
  api/            The API's own log files, one per day (shown on the Logs page)
  worker/         The Worker's own log files, one per day (shown on the Logs page)
  logs/           What each service writes to its console (supervisord, PostgreSQL, Mosquitto, the gateway, nginx, and the API's and Worker's stdout)
  dataprotection/ ASP.NET Core Data Protection keys
  themes/         Your own colour themes, one JSON file each (see Themes in documentation/features/APP_AND_SETTINGS.md)
  .postgres_password   Auto-generated DB password (if not set via env var)
  .db_initialized      Marker written after full database setup completes
```

## Environment variables

### Required

| Variable | Description |
|----------|-------------|
| `SAIC_USER` | MG iSmart account email (must be the vehicle owner account) |
| `SAIC_PASSWORD` | MG iSmart account password |
| `SAIC_REGION` | Region the car is registered in: `eu` (default), `au`, `tr` or `br` -- automatically mapped to the right API endpoint |
| `CORS_ORIGIN` | Exact URL you use to open the app, e.g. `http://192.168.1.100:8080` |

By default the web login uses the same `SAIC_USER` and `SAIC_PASSWORD` credentials, and there is no separate signup flow. Set `AUTH_USERNAME` / `AUTH_PASSWORD` for dedicated credentials, so the GarageStack password is not also the MG account's (the log warns at startup until you do), or hand sign-in over to your own identity provider with the `OIDC_*` variables below -- see [`AUTHENTICATION.md`](../../documentation/AUTHENTICATION.md).

### Optional

For phone GPS, set `DAWARICH_URL` and `DAWARICH_API_KEY` as container variables, recreate the
container, then identify and link your phone trackers under Settings. Both embedded .NET
services inherit them.
Dawarich can run in separate containers on the same host: use its published host/LAN address or
a shared Docker network name, not `localhost`. The optional `DAWARICH_FUSION_DELAY_MINUTES`
defaults to 15. The [Phone GPS setup](../../documentation/PHONE_GPS.md) guide explains how to
identify trackers from their IDs and last-seen times.

Every other variable works here as well, under the same name as in Docker Compose. They are all listed, with their defaults, in [`CONFIGURATION.md`](../../documentation/CONFIGURATION.md): push notifications, single sign-on, the map's data sources, the Dutch registration (RDW) lookups, tyre pressure bands, the traction battery's real size, the rate limit and the Home Assistant broker login. A few behave differently in this image:

| Variable | In this image |
|----------|---------------|
| `POSTGRES_PASSWORD` | Generated on first start and saved to `/data/.postgres_password` when not set. Set it only if you need a known value, for example to connect an external tool to the database. |
| `MQTT_BROKER_PASSWORD` | Generated on every start when not set. Set it if you publish port 1883 and connect other clients. |
| `MQTT_HOST` / `MQTT_PORT` | Ignored: the services always use the broker inside the container. |
| `AUTH_COOKIE_SECURE` | Defaults to `auto`: the session cookie is marked Secure whenever GarageStack is opened over HTTPS (also behind a TLS-terminating proxy), and a plain-HTTP LAN address still works. `true` always marks it Secure, `false` never does. |

## Building the image

The Dockerfile must be built from the **repository root**, not from this directory, because it copies source from `frontend/` and `src/`.

macOS/Linux:

```bash
docker build \
  -f docker/all-in-one/Dockerfile \
  -t garagestack-aio:local \
  .
```

Windows (PowerShell):

```powershell
docker build `
  -f docker/all-in-one/Dockerfile `
  -t garagestack-aio:local `
  .
```

## Running

### macOS/Linux

```bash
docker run -d \
  --name garagestack \
  --restart unless-stopped \
  --security-opt no-new-privileges:true \
  -p 8080:80 \
  -v ./garagestack-data:/data \
  -e SAIC_USER=your@email.com \
  -e SAIC_PASSWORD=yourpassword \
  -e SAIC_REGION=eu \
  -e CORS_ORIGIN=http://localhost:8080 \
  ghcr.io/joszz/garagestack:latest
```

### Windows (PowerShell)

> **Important:** always use PowerShell, **not Git Bash**. Git Bash (MSYS) mangles the container-side path `/data` into a Windows path, which silently breaks the volume mount.

```powershell
docker run -d `
  --name garagestack `
  --restart unless-stopped `
  --security-opt no-new-privileges:true `
  -p 8080:80 `
  -v "${PWD}\garagestack-data:/data" `
  -e SAIC_USER=your@email.com `
  -e SAIC_PASSWORD=yourpassword `
  -e SAIC_REGION=eu `
  -e CORS_ORIGIN=http://localhost:8080 `
  ghcr.io/joszz/garagestack:latest
```

> `POSTGRES_PASSWORD` is omitted -- a random password is auto-generated on first start and saved to `/data/.postgres_password`. Pass `-e POSTGRES_PASSWORD=yourpassword` if you need a known value (e.g. to connect with an external DB tool).

> **Image tags:** `latest` is the newest release: it only gets new code when a release is published, plus a weekly rebuild for security fixes. Pin a version (`0.18.1`) to choose when you update. `edge` follows `main` and gets every merged change before it is released, database migrations included; going back from `edge` to a release is not supported once such a migration has run.

Once running, open `http://localhost:8080` in your browser. The first start initialises PostgreSQL before the .NET services come up, which can take up to a minute (the health check allows two).

## Managing the container

### View live logs (PowerShell or bash)

```powershell
docker logs -f garagestack
```

The API's and the Worker's own log files are on the **Logs** page in the web UI. On disk they are in `/data/api` and `/data/worker`; the other services' console output is in `/data/logs`:

```powershell
# Tail today's API log from the host
Get-Content -Wait (Get-ChildItem garagestack-data\api\api-*.log | Sort-Object Name | Select-Object -Last 1)

# The gateway's output
Get-Content -Wait garagestack-data\logs\saic-gateway.log
```

### Stop and start

```powershell
docker stop garagestack
docker start garagestack
```

The container picks up where it left off on restart -- the database and data protection keys are persisted in the mounted `garagestack-data` directory.

### Remove

```powershell
docker rm -f garagestack
```

This removes the container but **keeps** `garagestack-data`. To also wipe the data:

```powershell
docker rm -f garagestack
Remove-Item -Recurse -Force garagestack-data
```

### Backup and restore

Everything -- the PostgreSQL database, Mosquitto retained messages, logs, and DataProtection keys -- lives under `garagestack-data`. Stop the container first so nothing is mid-write, then copy the whole directory:

```powershell
docker stop garagestack
Copy-Item -Recurse garagestack-data garagestack-data-backup
docker start garagestack
```

```bash
docker stop garagestack
cp -r garagestack-data garagestack-data-backup
docker start garagestack
```

To restore, stop the container, replace `garagestack-data` with the backup, and start it again. Only the database (`garagestack-data/db/postgres`) and DataProtection keys (`garagestack-data/dataprotection`) actually matter for disaster recovery -- losing the keys just logs everyone out, it doesn't lose any vehicle data.

A dump of the database alone, taken while the container runs, is a smaller backup that also moves between PostgreSQL versions:

```bash
docker exec -u postgres garagestack pg_dump --clean --if-exists garagestack > garagestack-backup.sql
```

### Moving to a new PostgreSQL major version

The image bundles PostgreSQL 18, and a PostgreSQL major version cannot read the data directory of another. An update never changes it on its own: when a release moves the image to the next major version, its release notes say so, and the database moves over by dump and restore. Replace `garagestack` with your `POSTGRES_DB` if you changed it.

1. **Dump the database with the image you run now**, as above, and keep a copy of the whole folder too:

   ```bash
   docker exec -u postgres garagestack pg_dump --clean --if-exists garagestack > garagestack-backup.sql
   docker stop garagestack
   cp -r garagestack-data garagestack-data-backup
   ```

2. **Put the old database aside**, so the new image starts a fresh one. `.db_initialized` is what tells the container its database is set up already:

   ```bash
   docker rm garagestack
   mv garagestack-data/db/postgres garagestack-data/db/postgres-old
   rm garagestack-data/.db_initialized
   ```

3. **Start the new image** with your usual `docker run` command, and wait for the web interface to answer. It creates an empty database, keeping the password in `.postgres_password`.

4. **Load the dump into it**, with the API and the Worker stopped so nothing writes meanwhile. The dump drops the empty tables before it loads its own:

   ```bash
   docker exec garagestack supervisorctl stop api worker
   docker exec -i -u postgres garagestack psql -v ON_ERROR_STOP=1 garagestack < garagestack-backup.sql
   docker exec garagestack supervisorctl start api worker
   ```

5. **Check the app**, then remove `garagestack-data/db/postgres-old` and the backup copy once you are sure. To go back instead, stop the container, put `garagestack-data-backup` back in place of `garagestack-data`, and run the previous image.

Docker Compose with the bundled database works the same way: dump with `docker compose exec postgres pg_dump ...`, start the new `postgres` image on a fresh volume, and restore with `psql` (see [Backup and restore](../../documentation/UPDATING_AND_BACKUP.md#backup-and-restore)).

## Troubleshooting

### 28P01: password authentication failed for user "garagestack"

The API crash-loops with this error when it cannot connect to the embedded PostgreSQL instance. This most commonly happens when the data directory (`garagestack-data`) contains a partially-initialised database cluster from a previous container version that crashed during first-run setup.

**Fix:** wipe the data directory and let the container reinitialise from scratch.

PowerShell:

```powershell
docker rm -f garagestack
Remove-Item -Recurse -Force garagestack-data
```

Linux/macOS:

```bash
docker rm -f garagestack
rm -rf garagestack-data
```

Then run the container again. The database, credentials, and data protection keys will all be regenerated automatically.

> Note: if the `garagestack-data` directory was created by Docker on Linux (including WSL2), the files inside are owned by Linux UIDs and may not be deletable from Windows Explorer or PowerShell. Use the commands above which force-remove them.

### Container starts but the web UI returns 502

PostgreSQL or the .NET API is still starting up. The API waits for PostgreSQL before it starts, so on a first start (which also initialises the database) allow up to a minute after `docker start`. `/api/health` answers once the API is up. Watch the logs:

```powershell
docker logs -f garagestack
```

Look for `[garagestack] Starting all services via supervisord...` and then all six services reaching `RUNNING` state in the supervisord output.

### Cannot log in with my MG iSmart credentials

Unless you configured something else, the web login uses your `SAIC_USER` / `SAIC_PASSWORD` environment variables directly -- there is no separate account. Check that those values match exactly what you use in the MG iSmart app. The SAIC gateway in the container will also need a few minutes to establish its first session with the MG cloud.

Note that setting `OIDC_AUTHORITY` replaces this login: the page then offers only "Sign in with ...", unless `AUTH_PASSWORD_LOGIN_ENABLED=true` keeps both. See [`AUTHENTICATION.md`](../../documentation/AUTHENTICATION.md).

## Unraid Community Apps

Import the template from `unraid/garagestack.xml`. Fill in at minimum:

1. **MG iSmart Email / Password / Region**
2. **App URL** -- the address you use in your browser (e.g. `http://192.168.1.50:8080`)

**Database Password** is optional -- if left blank a strong random password is auto-generated on first start and saved to `/data/.postgres_password`. You only need to set it explicitly if you want to connect to the embedded database with an external tool.

The **VAPID** keys are optional -- left blank, GarageStack makes its own pair for push notifications on the first start and keeps it in the database.

The **OIDC** fields under "Show advanced settings" are optional too. Fill them in to sign in through Authentik, Authelia, Keycloak or any other OpenID Connect provider instead of the built-in login -- see [`AUTHENTICATION.md`](../../documentation/AUTHENTICATION.md).

> **Note on the MG account:** see the [MG iSmart account and session limits](../../documentation/INSTALLATION.md#mg-ismart-account-and-session-limits) section in the installation guide.
