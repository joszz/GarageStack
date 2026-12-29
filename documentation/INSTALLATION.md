# Installing GarageStack

Two ways to run it, both in Docker, and both with the same features. Read [the part about your MG account](#mg-ismart-account-and-session-limits) first: it is what most first installs trip over.

| | All-in-one container | Docker Compose |
| --- | --- | --- |
| **Good for** | Unraid, a NAS, or getting going with one command | A server where you already run Compose stacks |
| **Runs as** | One container with everything in it, database included | One container per service |
| **Database** | Built in | Bundled, or your own PostgreSQL server |
| **Start here** | [All-in-one container](#all-in-one-container) | [Docker Compose](#docker-compose) |

## MG iSmart account and session limits

> [!IMPORTANT]
> **The MG servers allow one session per account.** Signing in anywhere else with the account GarageStack uses, the official MG app included, ends GarageStack's session. No data arrives until it has signed in again.

GarageStack also needs the vehicle's **owner account**. A shared or secondary account may not register the alarm switches and fails with error 1100003.

So keep the owner account for GarageStack, and give the MG app a secondary account:

1. In the MG app, go to **Settings > Account management > Add secondary account** (the wording varies by region and app version).
2. Invite a second email address, and accept the invite on that account.
3. Give the secondary account access to your car.
4. Sign in to the MG app with the secondary account, and use the owner account for `SAIC_USER` and `SAIC_PASSWORD` in GarageStack.

The same goes for Home Assistant: do not add an MG integration there, but connect it to GarageStack's MQTT broker, so both share one session. See [`HOME_ASSISTANT.md`](HOME_ASSISTANT.md).

## Prerequisites

- **A 64-bit host.** The images are published for `linux/amd64` (Intel and AMD) and `linux/arm64` (Raspberry Pi 4 or 5 with a 64-bit OS, Apple Silicon, ARM servers), and Docker pulls the right one by itself. 32-bit ARM (`armv7`) is not supported.
- **Docker 23.0 or later**, or Podman with Docker Compose compatibility. The relative `./garagestack-data` mount below needs 23.0.
- **Docker Compose 2.20 or later**, for the Compose way only. It comes with Docker Desktop; on Linux, install the `docker-compose-plugin` package.
- **An MG iSmart account** with your car already linked in the official app.
- **Internet access from the host**, for the MG servers and the services listed under [What leaves your network](PRIVACY_AND_SECURITY.md#what-leaves-your-network).

## All-in-one container

One image that holds every service: nginx, the API, the Worker, PostgreSQL, Mosquitto and the SAIC gateway.

```bash
docker run -d \
  --name garagestack \
  --security-opt no-new-privileges:true \
  -p 8080:80 \
  -v ./garagestack-data:/data \
  -e SAIC_USER=your@email.com \
  -e SAIC_PASSWORD=yourpassword \
  -e SAIC_REGION=eu \
  -e CORS_ORIGIN=http://192.168.1.100:8080 \
  ghcr.io/joszz/garagestack:latest
```

- `SAIC_REGION` is where the car is registered: `eu`, `au`, `tr` or `br`.
- `CORS_ORIGIN` is the exact address you open in your browser, port included.
- The database password is made on the first start and kept in `/data/.postgres_password`. Pass `POSTGRES_PASSWORD` only if you need to know it, for an external database tool for example.

Then open the address and [sign in](#signing-in-for-the-first-time).

**On Unraid**, find GarageStack in Community Apps, or import `unraid/garagestack.xml`, and fill in the template.

The [all-in-one README](../docker/all-in-one/README.md) has the volume layout, managing the container and the Unraid steps.

## Docker Compose

A container per service. The images are the published ones, so nothing is built on your machine: the clone brings the compose file and the broker's configuration.

### 1. Clone the repository

```bash
git clone https://github.com/joszz/garagestack.git
cd garagestack
```

### 2. Create your `.env` file

```bash
cp .env.example .env
```

Open `.env` and fill in at least these:

| Variable | What to fill in |
| --- | --- |
| `SAIC_USER` | Email address of the MG iSmart owner account |
| `SAIC_PASSWORD` | Its password |
| `SAIC_REGION` | Where the car is registered: `eu` (default), `au`, `tr` or `br` |
| `CORS_ORIGIN` | The address you open in your browser, for example `http://192.168.1.100:8080` |
| `POSTGRES_PASSWORD` | Make one with `openssl rand -hex 32`. With your own PostgreSQL server: the password it already has |
| `MQTT_BROKER_PASSWORD` | Make one with `openssl rand -hex 32`. The broker is always the bundled one, so this is always needed |

`docker compose up` refuses to start until both passwords are set. For a region that is not listed, set `SAIC_REST_URI` to the address of its MG API.

### 3. Start the stack

With the bundled PostgreSQL:

```bash
docker compose --profile bundled-postgres up -d
```

With your own PostgreSQL server, set `POSTGRES_HOST`, `POSTGRES_PORT`, `POSTGRES_USER`, `POSTGRES_DB` and `POSTGRES_PASSWORD` in `.env` to match it, and leave the profile out:

```bash
docker compose up -d
```

If that server runs on the same machine, GarageStack can also use its [Unix socket](CONFIGURATION.md#connecting-through-a-unix-socket) instead of the network.

The app is on port `8080`, or on `FRONTEND_PORT` if you set that. Open it and [sign in](#signing-in-for-the-first-time).

To build GarageStack from the clone instead, for your own basemap or your own changes, see [Building from source](CONFIGURATION.md#building-from-source).

## Signing in for the first time

Without further configuration you sign in with your MG account, `SAIC_USER` and `SAIC_PASSWORD`.

Better is a login of its own: set `AUTH_USERNAME` and `AUTH_PASSWORD`, so that whoever learns the GarageStack password does not also have your MG account. The log reminds you at every start until you do. Or let your own identity provider handle it: see [`AUTHENTICATION.md`](AUTHENTICATION.md).

The first data can take a few minutes, and a sleeping car reports only when it next wakes up. Still nothing? See [Nothing has arrived since installing](TROUBLESHOOTING.md#nothing-has-arrived-since-installing).

## Check your battery size

For a car with a plug, do this once, as soon as the car has appeared. **Every kWh figure is counted on the battery's size, and the car does not say what that is.** With 54 kWh instead of 43, the energy used, the consumption and the kWh charged all read a quarter too high.

1. Open the **HV Battery** card on the dashboard. **Total capacity** is the size in use.
2. Compare it with the size of your version of the car, from its papers or the brochure. If those give two, take the usable (net) one.
3. If it differs, or there is no **Total capacity**, fill in yours under **Settings > Vehicle > Battery capacity**. That applies at once, to past days as well.

Percentages and distances do not depend on it, and a hybrid without a plug can skip this.

- **On a full electric car** the size is looked up by its model, and can be wrong. An MG4 EV Urban comes with 43 or 54 kWh, and nothing it sends says which. A model that is not known counts as 72.5 kWh. The setting says **Not set** while the looked-up size is in use.
- **On a plug-in hybrid** there is no energy used in kWh until you fill in the size.
- **Not sure which battery you have?** Divide the kWh a charger delivered by the part of the battery it filled. 42 kWh from 10 to 99 % is 42 / 0.89 = 47 kWh. About a tenth of that is lost while charging, so this is a 43 kWh battery, not one of 54.
- **Home Assistant** reads the gateway's own figures, which this setting does not change. Correct those with [`BATTERY_CAPACITY_MAPPING`](CONFIGURATION.md#how-often-the-gateway-asks-the-car) on the gateway.

## Choosing a version

| Tag | What you get |
| --- | --- |
| `latest` | The newest release. It gets new code only when a release is published, plus a weekly rebuild for security fixes |
| A version, such as `0.41.0` | That release, until you change the tag yourself |
| `edge` | Every change merged into `main`, before it is released, database migrations included. Going back to a release is not supported once such a migration has run |

With the all-in-one container and on Unraid, the tag is part of the image name. With Docker Compose, set `GARAGESTACK_TAG` in `.env`.

## What to set up next

Everything else is optional, and can wait until you have seen the car appear:

- [HTTPS](HTTPS.md), which push notifications and installing GarageStack as an app both need
- [Push notifications](features/NOTIFICATIONS.md#setting-up-push)
- [Backups](UPDATING_AND_BACKUP.md#backup-and-restore)
- [Your tyre pressures](CONFIGURATION.md#the-car), also per car under **Settings > Vehicle**
- [Charging stations on the map](features/MAP.md#charging-stations), [weather reminders](CONFIGURATION.md#weather-forecast) and [Dutch registration data](features/PLANNER.md#dutch-registration-rdw)
- [Home Assistant](HOME_ASSISTANT.md)

Every setting, with its default, is in [`CONFIGURATION.md`](CONFIGURATION.md).
