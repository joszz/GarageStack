# Configuration reference

Every setting GarageStack reads from its environment, with its default and what it does. The
same names work for both ways of running it: Docker Compose reads them from `.env`, the
all-in-one container and the Unraid template take them as container variables.

- **Leave a variable empty to keep its default.** An empty value counts as unset everywhere, so a
  blank Unraid field or a blank line in `.env` never switches something off by accident.
- **Docker Compose passes each variable only to the containers that use it.** A name that
  `docker-compose.yml` does not list reaches no container, so adding your own name to `.env` has
  no effect until the compose file passes it on too.
- **Settings can also be given by their .NET key.** Each variable fills one setting of the API or
  the Worker, for example `MQTT_HOST` fills `Mqtt:Host`. The full list is in
  [`EnvironmentAliases.cs`](../src/GarageStack.Core/Configuration/EnvironmentAliases.cs). A key
  set directly in .NET's environment form (`Mqtt__Host`) wins over the variable. The all-in-one
  entrypoint relies on that for the values it works out itself, such as its internal broker.

## Required

| Variable | Default | What it does |
| --- | --- | --- |
| `SAIC_USER` | none | Email address of the MG iSmart account the car is registered to. It must be the owner account: a shared account cannot register the alarm switches the gateway needs. |
| `SAIC_PASSWORD` | none | Password of that account. |
| `CORS_ORIGIN` | `http://localhost:8080` | The exact address you open GarageStack on, including the port, for example `http://192.168.1.100:8080`. A browser on any other address is refused. |
| `POSTGRES_PASSWORD` | Compose: none. All-in-one: generated | Database password. Docker Compose refuses to start without it. The all-in-one container generates one on first start and keeps it in `/data/.postgres_password`. |
| `MQTT_BROKER_PASSWORD` | Compose: none. All-in-one: generated | Password of the broker login the services use. Docker Compose refuses to start without it. The all-in-one container generates one on every start unless you set it. |

## MG account and gateway

| Variable | Default | What it does |
| --- | --- | --- |
| `SAIC_REGION` | `eu` | Region the car is registered in: `eu`, `au`, `tr` or `br`, mapped to the right MG API endpoint. |
| `SAIC_REST_URI` | from `SAIC_REGION` | The MG API endpoint itself, for a region not in the list above. |
| `SAIC_STATUS_TIME_DRIFT_ACTION` | `reject` | What the gateway does when the car reports a time more than 15 minutes from now. `reject` drops the whole status. `drop-gps` keeps the status but discards its position, for cars whose timestamps GPS jamming corrupts. It then also accepts stale data, so leave it on `reject` unless you see the gateway refusing statuses for that reason. |
| `GATEWAY_REFRESH_DRIVING_SECONDS` | none (the gateway's 30) | Seconds between the gateway asking a car that is switched on, 30 to 3600. See [How often the gateway asks the car](#how-often-the-gateway-asks-the-car). |
| `GATEWAY_REFRESH_PARKED_SECONDS` | none (the gateway's 86400) | Seconds between the gateway asking a parked car, 3600 to 432000. A shorter period can drain the car's 12 V battery. |
| `GATEWAY_REFRESH_AFTER_SWITCH_OFF_SECONDS` | none (the gateway's 120) | Seconds between the gateway asking a car just switched off, 30 to 43200. |
| `GATEWAY_REFRESH_GRACE_SECONDS` | none (the gateway's 600) | How long after switching off the gateway keeps asking at that rate, 30 to 43200 seconds. |

### How often the gateway asks the car

The SAIC gateway asks the MG cloud for the car's state on a timetable of its own, made of four periods. Home Assistant shows them as **Gateway refresh** on the car's device page.

| Variable | Home Assistant name | Gateway default | What it does |
| --- | --- | --- | --- |
| `GATEWAY_REFRESH_DRIVING_SECONDS` | While driving | 30 s | How often the car is asked while it is switched on. |
| `GATEWAY_REFRESH_PARKED_SECONDS` | While parked | 86400 s (a day) | How often a parked car is asked. The gateway's own docs warn that a shorter period can drain the car's 12 V battery. |
| `GATEWAY_REFRESH_AFTER_SWITCH_OFF_SECONDS` | After switching off | 120 s | How often the car is asked just after it is switched off. |
| `GATEWAY_REFRESH_GRACE_SECONDS` | Grace period after switching off | 600 s | How long after switching off it keeps asking at that rate before falling back to the parked period. |

The gateway does not read these from its environment: it takes them as MQTT messages, one per car, on `saic/<MG account>/vehicles/<VIN>/refresh/period/<period>/set`. A message sent with the **retain** flag stays, because the broker keeps it and the gateway reads it again every time it starts. So there are three ways to set them:

- **GarageStack's variables** above. The API sends each one that is set to every car, retained, when it starts, and to a car added later within five minutes. A value outside the range in the table is taken as the nearest end of it, so a typo cannot have a parked car asked every minute; the API's log says when that happened. A variable left empty sends nothing.
- **Home Assistant**: change the numbers on the car's device page. Home Assistant sends them retained too. A variable that is set wins again the next time the API starts, so set each period in one place only.
- **By hand**, from the bundled broker's container, with your MG account's email and the car's VIN in the topic:

  ```bash
  docker compose exec mosquitto sh -c 'mosquitto_pub -h 127.0.0.1 -u "$MQTT_BROKER_USERNAME" -P "$MQTT_BROKER_PASSWORD" -r \
    -t "saic/you@example.com/vehicles/FAKEVN00000000001/refresh/period/afterShutdown/set" -m 60'
  ```

  In the all-in-one container (Unraid) it is `docker exec <container name> mosquitto_pub ...` with the broker login spelled out (`-u garagestack -P <password>`). Set `MQTT_BROKER_PASSWORD` on the container first: left empty, the container makes up a new password at every start, and nothing outside it knows it.

Emptying a variable again stops GarageStack sending it, but the value it sent last is still retained, so the gateway keeps using it. To give the gateway its default back, set the variable to the default from the table, or clear the retained message by hand (`-r -n` in place of `-m 60`) and restart the gateway.

The gateway reads a few more settings from its own environment, such as `CACHED_STATUS_INTERVAL` (read the state the MG cloud keeps, which does not wake the car), `BATTERY_CAPACITY_MAPPING`, `SAIC_MESSAGE_TIMEZONE` (the time zone of the MG server's message times, `Europe/Rome` unless set, for a car outside the EU) and `SAIC_RELOGIN_DELAY`. The compose file does not pass them on, so add them to the gateway in a `docker-compose.override.yml` (see [Settings without a variable](#settings-without-a-variable)):

```yaml
services:
  saic-mqtt-gateway:
    environment:
      CACHED_STATUS_INTERVAL: "1800"
```

In the all-in-one container, add them as extra variables on the container; the gateway inside it gets every variable the container has. The gateway's own README lists [every setting it reads from its environment](https://github.com/SAIC-iSmart-API/saic-python-mqtt-gateway#configuration) and [every MQTT setting and command](https://github.com/SAIC-iSmart-API/saic-python-mqtt-gateway#commands-over-mqtt). It describes the gateway's newest release, which can be ahead of the one GarageStack ships (the image tag in `docker-compose.yml`).

## Database (Docker Compose)

| Variable | Default | What it does |
| --- | --- | --- |
| `POSTGRES_HOST` | `postgres` | Database server. Keep the default for the bundled database (`--profile bundled-postgres`), or point it at your own server: its address, or the folder of its socket (see [Connecting through a Unix socket](#connecting-through-a-unix-socket)). |
| `POSTGRES_PORT` | `5432` | Database port. |
| `POSTGRES_DB` | `garagestack` | Database name. Also used by the all-in-one container. |
| `POSTGRES_USER` | `garagestack` | Database user. Also used by the all-in-one container. |
| `COMPOSE_PROJECT_NAME` | `garagestack` | Read by Compose itself: the prefix of every volume and network (`garagestack_postgres_data`). `docker-compose.yml` fixes it to `garagestack` so the folder it runs from does not matter. Set it only when your install started in a folder with another name, see [Updating](UPDATING_AND_BACKUP.md#coming-from-an-older-compose-install). |

### Connecting through a Unix socket

A PostgreSQL server of your own on the same machine can be reached through its socket instead of over the network. It then needs no published port, and no Docker network in common with GarageStack. The socket is a file in a folder, `/var/run/postgresql` by default, and the API and the Worker need that folder.

These steps are for a server in a container of its own. For one installed on the machine itself, see [below](#postgresql-installed-on-the-machine-itself).

1. **Have the socket ask for a password.** The official PostgreSQL image lets everyone on the socket in without one, as any user, so any container that gets the folder could open every database on the server. In the server's `pg_hba.conf` (`SHOW hba_file;` says where it is), change the line

   ```
   local   all   all   trust
   ```

   to

   ```
   local   all   all   scram-sha-256
   ```

   and run `SELECT pg_reload_conf();`. Commands such as `docker exec <container> pg_dump -U postgres ...` use the socket too, and now ask for a password. Add `-h 127.0.0.1` to those, backup scripts included, and they work as before.

2. **Share the folder.** Make a volume, and recreate the PostgreSQL container with it added as `-v postgres_socket:/var/run/postgresql`:

   ```bash
   docker volume create postgres_socket
   ```

3. **Point GarageStack at the folder** in `.env`. The database and the user have to exist already, and `POSTGRES_PASSWORD` is that user's password:

   ```bash
   POSTGRES_HOST=/var/run/postgresql
   POSTGRES_PORT=5432
   ```

   The port is part of the socket's file name (`.s.PGSQL.5432`). Use the one the server itself listens on, not the one Docker publishes it on.

4. **Give the API and the Worker the folder** in a `docker-compose.override.yml` (see [Settings without a variable](#settings-without-a-variable)):

   ```yaml
   services:
     api:
       volumes:
         - postgres_socket:/var/run/postgresql:ro
     worker:
       volumes:
         - postgres_socket:/var/run/postgresql:ro

   volumes:
     postgres_socket:
       external: true
   ```

5. **Start it** with `docker compose up -d`, without the `bundled-postgres` profile. To check, run this on the server: `client_addr` is empty for a connection through the socket.

   ```sql
   SELECT usename, client_addr FROM pg_stat_activity WHERE datname = 'garagestack';
   ```

Always share the folder, never the socket file: PostgreSQL makes a new file each time it starts, and a container that was given the old one cannot connect again.

#### PostgreSQL installed on the machine itself

On Linux, mount the machine's own folder in step 4, and leave out the `volumes:` block at the end:

```yaml
services:
  api:
    volumes:
      - /var/run/postgresql:/var/run/postgresql:ro
  worker:
    volumes:
      - /var/run/postgresql:/var/run/postgresql:ro
```

Instead of step 1, add a line for GarageStack to `pg_hba.conf`, with your database and user, above the other `local` lines:

```
local   garagestack   garagestack   scram-sha-256
```

Many Linux packages set those other lines to `peer`, which goes by the name of the Linux user. The user inside the container has no such name on your machine, so `peer` refuses it.

## MQTT broker

| Variable | Default | What it does |
| --- | --- | --- |
| `MQTT_BROKER_USERNAME` | `garagestack` | Username of the broker login the services use. |
| `MQTT_HOST` | Compose: `mosquitto` | Broker the API and Worker connect to. The gateway container publishes to `mosquitto` (the broker address in its section of `docker-compose.yml`), so change both together. The all-in-one container always uses its own. |
| `MQTT_PORT` | `1883` | Port of that broker. |
| `MQTT_EXTERNAL_PORT` | `1883` | Host port the bundled broker is published on (Docker Compose). |
| `MQTT_BIND_ADDRESS` | `127.0.0.1` | Interface that port is bound to (Docker Compose). Set `0.0.0.0` only to reach the broker from other devices. |
| `HA_MQTT_USERNAME` / `HA_MQTT_PASSWORD` | none | A second broker login for Home Assistant, limited to the car's topics and Home Assistant discovery. Empty skips it. See [`HOME_ASSISTANT.md`](HOME_ASSISTANT.md). |

## Signing in

The full guide, with provider examples, is [`AUTHENTICATION.md`](AUTHENTICATION.md).

| Variable | Default | What it does |
| --- | --- | --- |
| `AUTH_USERNAME` / `AUTH_PASSWORD` | `SAIC_USER` / `SAIC_PASSWORD` | Credentials of the built-in login. |
| `AUTH_PASSWORD_LOGIN_ENABLED` | on while no OIDC provider is set | `true` keeps the built-in login next to single sign-on (break-glass access), `false` switches it off. |
| `AUTH_COOKIE_SECURE` | `auto` in the Docker deployments | `auto` marks the session cookie `Secure` whenever the browser uses HTTPS, also behind a TLS-terminating proxy, and keeps plain HTTP working. `true` always marks it (plain HTTP then cannot log in), `false` never does. Unset outside Docker, cookies are secure unless the API runs in development. |
| `AUTH_SESSION_LIFETIME_HOURS` | `168` | How long a single sign-on (OIDC) session lasts, from 1 to 8760 hours. A password sign-in lasts 12 hours, or 30 days with "Remember me". |
| `OIDC_AUTHORITY` | none | Issuer URL of your identity provider. Setting it switches to single sign-on and turns the built-in login off. |
| `OIDC_CLIENT_ID` / `OIDC_CLIENT_SECRET` | none | Client credentials from the provider. The secret stays empty for a public (PKCE-only) client. |
| `OIDC_ALLOWED_GROUPS` / `OIDC_ALLOWED_EMAILS` | none | Who may sign in. Leave both empty only if the provider itself restricts the application. |
| `OIDC_GROUPS_CLAIM` | `groups` | Claim the allowed groups are matched against. |
| `OIDC_SCOPES` | `openid profile email` | Scopes to request. |
| `OIDC_PROVIDER_NAME` | `SSO` | Name on the sign-in button. |
| `OIDC_AUTO_LOGIN` | `false` | `true` skips the login page and goes straight to the provider. |
| `OIDC_REDIRECT_URI` | worked out per request | Only for setups where GarageStack cannot work out its own address, such as chained proxies. Must end in `/api/auth/oidc/callback`. |
| `OIDC_REQUIRE_HTTPS_METADATA` | `true` | `false` only for a provider on plain HTTP in your own network. |

## Push notifications

| Variable | Default | What it does |
| --- | --- | --- |
| `VAPID_PUBLIC_KEY` / `VAPID_PRIVATE_KEY` | made on the first start | Web Push keys. Left empty, GarageStack makes a pair and keeps it in the database. To use your own, set both (`npx web-push generate-vapid-keys`); changing them means switching push on again on every device. |
| `VAPID_SUBJECT` | `CORS_ORIGIN` when it is https, otherwise `mailto:admin@garagestack.local` | The contact sent to the push services (Google, Mozilla, Apple) with every notification: `mailto:you@example.com` or an https URL. |
| `NOTIFICATION_LANGUAGE` | `en` | Language of the notification texts: `en`, `nl`, `es`, `fr`, `pt` (Brazilian Portuguese) or `pt-PT` (European Portuguese). The Worker writes them and has no browser to ask. |

## Map and place names

| Variable | Default | What it does |
| --- | --- | --- |
| `OPENCHARGEMAP_API_KEY` | none | Key for the charging station layer, free at [openchargemap.org](https://openchargemap.org/site/develop). Empty hides the layer. |
| `OVERPASS__BASEURL` | `https://overpass-api.de/api/interpreter` | Overpass endpoint for the fuel station, service area and speed camera layers. Only worth changing for your own instance. |
| `SPEEDCAMERAS__ENABLED` | `true` | `false` removes the speed camera layer from the deployment, for where showing camera positions is restricted. |
| `GEOCODING__ENABLED` | `true` | `false` keeps coordinates away from the geocoder: the trip list falls back to dates. |
| `GEOCODING__BASEURL` | `https://nominatim.openstreetmap.org` | Nominatim endpoint for place names. |
| `MAPMATCHING__ENABLED` | `true` | `false` keeps trip geometry away from the matcher: trips are drawn from their raw fixes. |
| `MAPMATCHING__BASEURL` | `https://valhalla1.openstreetmap.de` | Valhalla endpoint for snapping trips onto roads. |

## Dutch registration (RDW)

For a car with a Dutch licence plate, GarageStack can show when its APK runs out, its open
recalls and whether it is insured, from the [RDW's open data](https://opendata.rdw.nl). Off
until you switch it on. **The plate is the only thing that leaves your network**: it is sent to
`opendata.rdw.nl`, together with the RDW's own reference codes for the recalls it lists. Nothing
about your account, the car's position or its telemetry goes with it. The RDW's data is public,
needs no key and is free to reuse. The plate itself is entered under Settings > Vehicle > Licence plate,
which only appears once this is on.

| Variable | Default | What it does |
| --- | --- | --- |
| `RDW_ENABLED` | `false` | `true` looks the plate up at the RDW: once as soon as it is entered, then by the Worker every `RDW_REFRESH_HOURS`. The dashboard gets an RDW card, and notifications come for a new open recall, the APK a month and a week before it runs out and once it has, and a car with no WAM insurance on record. Off, nothing is sent, and the plate field, the card and the notification type are not shown. |
| `RDW_REFRESH_HOURS` | `24` | Hours a lookup is kept before the Worker asks again. One hour at the least. |
| `RDW_APP_TOKEN` | none | A Socrata app token, sent as `X-App-Token`. Not needed: requests without one work, but share a lower rate limit with everyone else asking anonymously. Free to create with an account on the RDW's open data portal. |

## Weather forecast

GarageStack can fetch the hourly forecast for where the car is parked, from
[Open-Meteo](https://open-meteo.com). Off until you switch it on. **The parked spot, rounded to
about a kilometre, is the only thing that leaves your network**: no account, plate or VIN goes
with it, and each rounded spot is asked at most once an hour. Open-Meteo needs no key; its public
service is free for non-commercial use, and it can be self-hosted.

What uses it:

- **Climate schedules.** A schedule that runs "only when cold" or "only when hot" needs an outside
  temperature, and a car parked overnight has no recent reading of its own. The forecast for that
  hour then decides.
- **The planner's week.** The coldest and warmest hour of each of the next seven days, and the rain,
  where the car last was. Asked when the planner is opened.
- **Rain on an open window.** A car parked with a window open gets a notification when rain is
  forecast within the hour, once per parking. The notification type is only offered while this is on.
- **Frost before you leave.** The evening before the car usually leaves the saved place it is
  parked at (learned from its trips, as for climate schedules before you leave), a notification
  when the forecast goes down to 2 °C or below, with a button that books a front defrost a quarter
  of an hour before leaving. Departures and the time in the notification follow the server's time
  zone (`TZ`).
- **Winter and summer tyres.** When every day of the coming week averages below 7 °C, a
  notification says it is time for winter tyres; once winter tyres are on and every day averages
  above 7 °C in spring or summer, it is time for summer tyres again. Set which tyres are on under
  **Settings > Vehicle > Tyres on the car**, or press **Fitted** on the notification; all-season tyres get no
  reminders. A season's reminder is not repeated within 60 days.

| Variable | Default | What it does |
| --- | --- | --- |
| `WEATHER_ENABLED` | `false` | `true` fetches the forecast for the parked spot when a feature needs it. Off, nothing is sent, schedules without a recent reading simply run, and the weather notification types are not shown. |
| `WEATHER_URL` | `https://api.open-meteo.com` | The Open-Meteo endpoint, for a self-hosted instance. |

## Phone GPS (Dawarich)

Optional, off until both connection settings are supplied and a tracker is linked to a vehicle.
See [Phone GPS setup](PHONE_GPS.md). The API and Worker must receive the same configuration.
The preview compose overlay inherits these variables from the main compose file. The setup
guide explains how to identify a tracker from its ID and last-seen time, and when to link more
than one.

| Variable | Default | What it does |
| --- | --- | --- |
| `DAWARICH_URL` | none | Dawarich's base HTTP(S) URL, reachable from the containers. No credentials, query string or fragment. Redirects are not followed. |
| `DAWARICH_API_KEY` | none | API key for the Dawarich user whose trackers should be available. Sent as a Bearer header, never in the request URL or exported data. |
| `DAWARICH_FUSION_DELAY_MINUTES` | `15` | Minutes after a trip ends before phone positions are fetched. Between 1 and 1440. Allow enough time for the phone to upload. |

## The car

Each car can also have a name of your own, and its own battery size, tyre pressures, warning levels and climate run length, under Settings > Vehicle (`/api/vehicles/{vin}/settings`). These variables are the defaults: a car takes them for every value its own settings leave empty, so an install that never opens those settings behaves as before. `STALE_DATA_HOURS` stays the same for every car. The vehicle type override is kept with the car there too.

| Variable | Default | What it does |
| --- | --- | --- |
| `TYRE_PRESSURE_LOW_BAR` / `TYRE_PRESSURE_GOOD_BAR` / `TYRE_PRESSURE_HIGH_BAR` | `2.2` / `2.6` / `3.2` | Tyre pressure bands in bar, for the diagram's colours and the tyre notifications. Set them from your car's placard. |
| `TYRE_PRESSURE_DROP_BAR` | `0.15` | How far, in bar, one tyre may fall behind the other three over two weeks before it is reported as a possible slow puncture. `0` switches the alert off. |
| `AUX_BATTERY_LOW_VOLT` | `12.0` | 12V battery voltage a parked car is warned below, once several polls in a row show it. Sent once per parking, and again when it has dropped another 0.3 V. `0` switches the alert off. |
| `LOW_FUEL_PERCENT` | `15` | Fuel level, in percent, a hybrid or plug-in hybrid is warned below. `0` switches the alert off. |
| `LOW_EV_PERCENT` | `20` | Charge level, in percent, a plug-in car is warned below. `0` switches the alert off. |
| `STALE_DATA_HOURS` | `48` | Hours without a report from the car before GarageStack warns that data has stopped arriving. Keep it above the gateway's poll of a sleeping car, once a day by default. `0` switches the alert off. |
| `CLIMATE_RUN_MINUTES` | `10` | How long climate runs when started from GarageStack, in minutes: `10`, `20`, `30` or `40`. The car stops remote climate after 10 minutes by itself, so the Worker starts it again each time until the run is over. The climate controls start on this length, and each start can pick another. Any other value keeps `10`. Some cars may take only a few starts in a row; a start the car refuses ends the run and says so. |
| `HV_BATTERY_CAPACITY_KWH` | none | Usable size of the traction battery in kWh. MG reports a nominal 72.5 kWh pack and the gateway only corrects that for the BEVs it knows, so the kWh figures are far too large on a hybrid (an MG HS Hybrid+ carries 1.83) and on a plug-in hybrid. The energy used (today, per day, since the last charge, and the efficiency from it) comes on the same nominal pack, so it is rescaled to this size too. Empty keeps the gateway's figures on a BEV, which can be a guess: [check your battery size](INSTALLATION.md#check-your-battery-size). Any other car then shows its charge as a percentage only and its energy used not at all. |

## Stored data

| Variable | Default | What it does |
| --- | --- | --- |
| `TELEMETRY_FULL_DETAIL_DAYS` | `365` | Days of telemetry kept exactly as the car reported it. Older telemetry is folded into one row per quarter of an hour, keeping the latest value of every reading, each day's totals and the saved trips. Below `90` is raised to `90`, the furthest back the map reads; the statistics read further back, but per day, which compaction keeps. `0` keeps every row. See [Data kept over time](ARCHITECTURE.md#data-kept-over-time). |

## API, logging and ports

| Variable | Default | What it does |
| --- | --- | --- |
| `RATE_LIMIT_GLOBAL_PER_MINUTE` | `120` | Requests per minute the API accepts from one address. Raise it when several people share one public address. Login and the widget keep their own, tighter limits. |
| `API_REFERENCE_ENABLED` | `false` | `true` serves the API reference page at `/api/reference/` and links it under Settings, API tokens: every endpoint, tried out with your own session. It runs the Scalar library on GarageStack's own address, so it is off until you want it. Demo mode and `ASPNETCORE_ENVIRONMENT=Development` serve it unless this says `false`. The OpenAPI document at `/api/openapi/v1.json` is served either way. See [`API.md`](API.md). |
| `API_TOKEN_COMMANDS_ENABLED` | `false` | `true` lets a signed-in account make an API token that sends commands to the car, for a script or a button at home. It ends within a year, and never unlocks the car or opens the boot. Switched off again, such tokens keep reading and send nothing. On in demo mode unless this says `false`. See [Tokens that send commands](API.md#tokens-that-send-commands). |
| `UPDATE_CHECK_ENABLED` | `true` | Once a day the API asks GitHub for the releases, and the menu says so when one is newer than the running version. See [the update notice](UPDATING_AND_BACKUP.md#the-update-notice). `false` keeps the API from contacting GitHub. A build without a version (from source without `APP_VERSION`) never asks. |
| `WIDGET_API_KEY` | none | Key for the Homepage dashboard widget endpoint. Empty switches the endpoint off. See [`WIDGET.md`](WIDGET.md). |
| `TZ` | UTC | The time zone the car is in, as an IANA name such as `Europe/Amsterdam`. The dashboard's figures for today, the times in notifications and when the summaries and reminders are sent follow it. |
| `DEBUG_LOGS` | `false` | `true` turns on debug logging in the API and the Worker, including a line for every API request. Without it, only refused (4xx), failed (5xx) and slow (over a second) requests are logged. |
| `LOG_RETAINED_FILES` | `30` | Log files each service keeps in its `logs` folder: one per day, and another whenever a day's file passes 100 MB. The oldest go first. |
| `WORKER_LOG_DIRECTORY` | none | Where the API finds the Worker's log files, so the log viewer (the Logs page) shows them as well as its own. The Compose file mounts the Worker's log volume at `/app/worker-logs` and sets this; the all-in-one image sets it itself. Unset, the Logs page shows the API's entries only. |
| `GARAGESTACK_TAG` | `latest` | Tag of the GarageStack images Docker Compose runs: `latest` (the newest release), a version such as `0.19.2`, `edge` (follows `main`, unreleased migrations included) or a preview such as `pr-123`. Run `docker compose pull` and `docker compose up -d` after changing it. The all-in-one container and Unraid choose the tag in the image name instead. |
| `FRONTEND_PORT` | `8080` | Host port of the web interface (Docker Compose). |
| `API_PORT` | `5000` | Host port of the API, bound to localhost (Docker Compose). The web interface does not need it. |

## Building from source

`docker-compose.yml` runs the published images. To build the API, the Worker and the frontend from your clone instead (your own basemap, your own changes), add `docker-compose.build.yml` on top of it. The database, broker and gateway stay as they are:

```sh
git pull
docker compose -f docker-compose.yml -f docker-compose.build.yml pull --ignore-buildable
APP_VERSION=$(git describe --tags) docker compose -f docker-compose.yml -f docker-compose.build.yml up -d --build
```

With the bundled database, add `--profile bundled-postgres` after `docker compose`, as you do for a normal start. To keep using plain `docker compose` commands, list both files once in `.env` with `COMPOSE_FILE=docker-compose.yml:docker-compose.build.yml` (on Windows, separate them with `;`, or set `COMPOSE_PATH_SEPARATOR`). Back to the published images: remove that line, then `docker compose pull` and `docker compose up -d`.

The variables below are baked in when the images are built, so they need `--build` (or `docker build --build-arg ...`) to take effect.

| Variable | Default | What it does |
| --- | --- | --- |
| `APP_VERSION` | `0.0.0-local` | Version shown at the bottom of the menu and used by the update notice. A build has no git history to read it from, so pass it as above; a leading `v` is fine. Published images carry their own. |
| `MAP_STYLE_DARK` / `MAP_STYLE_LIGHT` / `MAP_STYLE_COLORFUL` | OpenFreeMap's styles | MapLibre style URLs for your own basemap. Add the style's host to `connect-src` and `img-src` in `frontend/nginx-security-headers.conf` as well, or the browser refuses to load it. |
| `VITE_API_URL` | same address as the page | Development only: where `pnpm dev` sends API requests when the API is not behind the Vite proxy. Set it in `frontend/.env.development.local`. |
| `VITE_DEMO_MODE` | `false` | Shows the demo banner and the Demo Controls. The demo stack sets it. |

## Running outside Docker

The Docker images set these themselves.

| Variable | Default | What it does |
| --- | --- | --- |
| `ConnectionStrings__DefaultConnection` | none | PostgreSQL connection string for the API and the Worker, for example `Host=localhost;Database=garagestack;Username=garagestack;Password=...`. `Host` can also be the folder of the server's Unix socket, such as `/var/run/postgresql`. |
| `ASPNETCORE_ENVIRONMENT` | `Production` | `Development` relaxes CORS and CSRF for local work. The API reference at `/api/reference/` is there in every environment; see [`API.md`](API.md). |
| `DEMO_MODE` | `false` | `true` runs the API on built-in fake data, without a database, broker or gateway. See [`DEMO.md`](DEMO.md). |

## Settings without a variable

These are set by their .NET key in environment form. Docker Compose hands a container only the variables `docker-compose.yml` lists, so a line in `.env` does not reach these. Add them in a `docker-compose.override.yml` next to it instead:

```yaml
services:
  api:
    environment:
      ForwardedHeaders__TrustedProxies__0: "192.168.1.10"
```

In the all-in-one container, including Unraid, add them as extra variables on the container.

Compose reads `docker-compose.override.yml` by itself, and git ignores it, so `git pull` never touches it. With `COMPOSE_FILE` set in `.env` (see [Building from source](#building-from-source)), Compose reads only the files listed there: add the override to that list.

| Key | Default | What it does |
| --- | --- | --- |
| `Serilog__MinimumLevel__Override__<category>` | see `appsettings.json` | The log level for one source, for example `Serilog__MinimumLevel__Override__GarageStack.Worker.Mqtt=Debug` to see every MQTT message without `DEBUG_LOGS` opening every tap. |
| `Mqtt__ClientId` | `garagestack-worker` | The Worker's MQTT client id. The broker keeps its session and queued messages under it; change it only when two Workers share one broker. |
| `Cors__Origins__1`, `Cors__Origins__2`, ... | none | More addresses allowed next to `CORS_ORIGIN`. |
| `ForwardedHeaders__TrustedProxies__0`, ... | the private address ranges | The proxy addresses whose `X-Forwarded-For` and `X-Forwarded-Proto` headers are believed, each an address (`192.168.1.10`) or a range (`172.18.0.0/16`). Set it to stop anything else in those ranges from claiming another address, and list every proxy in front of the API: the frontend nginx container and, if you run one, your own reverse proxy in front of it. Containers get a new address when they are recreated, so give a Docker network as a range (`docker network inspect <network>` shows its subnet). A proxy left out is taken for the visitor: every visitor then shares its login rate limit, and requests through it count as plain HTTP, so a sign-in through an identity provider sends an `http://` redirect URI that does not match the registered one. The API logs a warning once when that happens. Left unset, sign-ins are also capped at 30 per 5 minutes per device in front of nginx, because any LAN device could otherwise claim a new address on every attempt; setting it turns that cap off. |

## Limiting resources

`docker-compose.yml` sets no memory or CPU limits, because no single number suits every host. To cap the containers, put limits in `docker-compose.override.yml` (see [Settings without a variable](#settings-without-a-variable)), then run `docker compose up -d`. These are starting points for a single car, not measured minimums:

```yaml
services:
  postgres:
    mem_limit: 1g
  api:
    mem_limit: 512m
  worker:
    mem_limit: 512m
  frontend:
    mem_limit: 128m
  mosquitto:
    mem_limit: 128m
  saic-mqtt-gateway:
    mem_limit: 256m
```

Before you settle on numbers:

- **A memory limit kills, it does not slow down.** A container that reaches its limit is stopped and restarted. Postgres then recovers from a crash, and the Worker can end up restarting over and over during a heavy job such as telemetry compaction or a data export. Run `docker stats` for a few days, through a long trip and a statistics page over a year, and leave plenty of room above the highest figure.
- **A CPU limit (`cpus: 0.5`) caps, it reserves nothing.** On a Raspberry Pi or a small NAS, half a slow core makes the API's start (migrations) and the heavier pages much slower, and a slow start can fail its health check. Some kernels, older Synology ones and some rootless Docker or Podman setups among them, cannot apply a CPU limit at all, and Docker then refuses to create the container.
- **Some hosts ignore memory limits.** Docker warns "Your kernel does not support memory limit capabilities" when the kernel's memory controller is off (on Raspberry Pi OS, adding `cgroup_enable=memory` to the kernel command line turns it on).

The all-in-one container runs every service in one container: give it one limit on the container instead (Unraid: *Extra Parameters*, for example `--memory=2g`).
