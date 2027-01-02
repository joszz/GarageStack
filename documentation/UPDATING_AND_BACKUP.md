# Updating, monitoring and backups

- [Updating](#updating)
- [Monitoring](#monitoring)
- [Backup and restore](#backup-and-restore)
- [Database size](#database-size)

## Updating

When a newer release is out, the version at the bottom of the menu lights up and gets an arrow. Click it to see what changed since your version. Read **Before you update** at the top first: it gathers what the upgrade needs from you, from every release in between.

> [!NOTE]
> The database is migrated by itself on startup, and only forwards. To go back to an older version, restore the backup you took before upgrading.

### Docker Compose

`git pull` brings the compose file up to date with the images:

```bash
git pull
docker compose pull
docker compose up -d
```

If you started with the bundled database, add `--profile bundled-postgres` after `docker compose`, as you did then.

### All-in-one container

```bash
docker pull ghcr.io/joszz/garagestack:latest
docker stop garagestack && docker rm garagestack
# Run your original docker run command again
```

Your data is in the mounted folder and stays. On Unraid, update the container from the Docker page.

### The update notice

GarageStack asks GitHub once a day for its releases. `UPDATE_CHECK_ENABLED=false` stops that. The version at the bottom of the menu opens **What's new** at any time:

- **Your version beside the newest**, and when GitHub last answered. **Check now** asks again, at most once every two minutes.
- **Every release you do not have yet**, then the one you run and the five before it. The notes are in English and leave out documentation, internal changes and dependencies; each release links to its full notes.
- **A dot beside the version** after an update, until you open it. Each browser keeps its own.
- **Support GarageStack**, at the end: links to GitHub Sponsors and Ko-fi, for whoever wants to donate. The app never asks anywhere else.

An image built from source knows its own version only when you pass `APP_VERSION`, see [Building from source](CONFIGURATION.md#building-from-source).

### A new PostgreSQL major version

An update never installs one by itself. Moving from 18 to the next one takes a dump from the old version and a restore into a fresh volume on the new one: see [Moving to a new PostgreSQL major version](../docker/all-in-one/README.md#moving-to-a-new-postgresql-major-version).

### Coming from an older Compose install

**From v0.19.2 or earlier.** The compose file built GarageStack from the clone up to v0.19.2, and pulls the release images since v0.20.0. Drop `--build` from your routine. The volumes, the project name and `.env` stay the same, so your data does too. If you build on purpose, add `docker-compose.build.yml` as described in [Building from source](CONFIGURATION.md#building-from-source).

**From a folder with another name.** Compose puts a project name in front of every volume (`garagestack_postgres_data`). That name used to be the folder's, and is now always `garagestack`. An install that started in another folder has its data under the old name. Before you update, run `docker compose ls`, and if the name there is not `garagestack`, add it to `.env`:

```bash
COMPOSE_PROJECT_NAME=mg   # the NAME column of docker compose ls
```

Without it, `docker compose up` stops with "The container name ... is already in use". Do not remove the old containers to get past that: GarageStack would start on new, empty volumes. If that already happened, see [My data is gone after switching](PREVIEW_BUILDS.md#my-data-is-gone-after-switching).

## Monitoring

Point an uptime monitor (Uptime Kuma, Home Assistant, ...) at `/api/health` on the web interface's address, for example `http://192.168.1.100:8080/api/health`. It needs no sign-in. It answers `200` while everything works and `503` when something does not, naming each part:

```json
{ "status": "healthy", "checks": { "database": "healthy", "mqtt": "healthy", "worker": "healthy" } }
```

| Check | Healthy when |
| --- | --- |
| `database` | The API reaches PostgreSQL |
| `mqtt` | The API reaches the broker it sends car commands through |
| `worker` | The Worker is running and subscribed to the broker. Right after the API starts it reads `degraded` (still `200`) until the Worker's first heartbeat arrives |

This covers the server. Trouble on the car's side, such as an MG session that expired or a car out of reach, comes as a [notification](features/NOTIFICATIONS.md#the-connection-to-the-car) instead.

Docker's own health checks follow the same signals: the Worker's container turns unhealthy when it loses the broker or the database, and so does the all-in-one container.

## Backup and restore

Two things are worth keeping:

- **The PostgreSQL database**: all telemetry, trips and settings.
- **The DataProtection keys**, which encrypt the login cookies. Losing them only signs everyone out.

The `mosquitto_data`, `worker_logs` and `api_logs` volumes need no backup.

### All-in-one container

Everything is under the `/data` mount (`garagestack-data/` in the quick start). Stop the container so nothing is mid-write, and copy the folder:

```bash
docker stop garagestack
cp -r garagestack-data garagestack-data-backup
docker start garagestack
```

To restore, stop the container, put the backup back in place of `garagestack-data`, and start it again. The [all-in-one README](../docker/all-in-one/README.md#backup-and-restore) also has the PowerShell version, and a dump of the database alone.

### Docker Compose with the bundled PostgreSQL

Replace `garagestack garagestack` with your `POSTGRES_USER` and `POSTGRES_DB` if you changed them. Back up:

```bash
docker compose exec postgres pg_dump -U garagestack garagestack > garagestack-backup.sql
```

Restore into a fresh database:

```bash
cat garagestack-backup.sql | docker compose exec -T postgres psql -U garagestack garagestack
```

### Docker Compose with your own PostgreSQL

There is no `postgres` service then, so talk to your own server, with the values from your `.env`:

```bash
pg_dump -h <POSTGRES_HOST> -p <POSTGRES_PORT> -U <POSTGRES_USER> <POSTGRES_DB> > garagestack-backup.sql
```

```bash
psql -h <POSTGRES_HOST> -p <POSTGRES_PORT> -U <POSTGRES_USER> <POSTGRES_DB> < garagestack-backup.sql
```

If GarageStack reaches a server in a container [through its socket](CONFIGURATION.md#connecting-through-a-unix-socket), run them in that container:

```bash
docker exec <container> pg_dump -h 127.0.0.1 -U <POSTGRES_USER> <POSTGRES_DB> > garagestack-backup.sql
```

```bash
docker exec -i <container> psql -h 127.0.0.1 -U <POSTGRES_USER> <POSTGRES_DB> < garagestack-backup.sql
```

### The DataProtection keys with Docker Compose

They are in the `api_dataprotection` volume. Back it up with the API stopped:

```bash
docker compose stop api
docker run --rm -v garagestack_api_dataprotection:/keys -v "$(pwd)":/backup alpine tar czf /backup/dataprotection-backup.tar.gz -C /keys .
docker compose start api
```

The volume's name starts with the Compose project name. If yours is not `garagestack`, `docker volume ls` shows it.

## Database size

Telemetry older than a year is folded into one row per quarter of an hour, so the database keeps growing, but far more slowly. Saved trips, each day's totals and the latest value of every reading are kept. Only the order of events within a quarter of an hour is lost.

This cannot be undone, so take a backup first if you want the raw rows. `TELEMETRY_FULL_DETAIL_DAYS` changes the period, and `0` keeps every row. See [Data kept over time](ARCHITECTURE.md#data-kept-over-time).
