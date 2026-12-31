# Privacy and security

GarageStack runs on your own hardware. The car's telemetry, its trips, your notifications and your settings stay on your server, apart from what the table below lists and what you connect to it yourself, such as Home Assistant or an AI assistant whose model runs in the cloud (see [`MCP.md`](MCP.md#privacy)).

## What leaves your network

A few features ask public services for what they know. Each one except the MG servers can be switched off or left unopened.

### Asked by the server

| Service | For | What it receives | Switch it off |
| --- | --- | --- | --- |
| MG / SAIC iSmart API | The car's data and commands | Your MG login, and the commands you send the car | Cannot be: it is where the car's data comes from |
| [Nominatim](https://nominatim.openstreetmap.org) | Place names | The coordinates of a trip's ends or of where the car is parked, and the interface language | **Settings > Map > Show place names**, or `GEOCODING__ENABLED=false` |
| [Valhalla](https://valhalla1.openstreetmap.de) | Trips snapped to the roads, speed limits | The GPS fixes of the trip you select on the map | **Snap to roads** under **Layers** on the map, or `MAPMATCHING__ENABLED=false` |
| [Overpass](https://overpass-api.de) | Fuel stations, service areas, speed cameras, car parks, car washes, air pumps, garages | The map tiles being looked at, and those around the car (0.5° squares, not the car's position) | Turn the layers off; `SPEEDCAMERAS__ENABLED=false` removes the camera layer |
| [Open Charge Map](https://openchargemap.org) | Charging stations | The map tiles being looked at, those around the car, and your key | Off until you set `OPENCHARGEMAP_API_KEY` |
| [RDW open data](https://opendata.rdw.nl) | APK, recalls, insurance | The licence plate, and the RDW's own codes for the recalls it lists | Off until `RDW_ENABLED=true` |
| [Open-Meteo](https://open-meteo.com) | Weather forecast | Where the car is parked, rounded to about a kilometre, at most once an hour per spot | Off until `WEATHER_ENABLED=true` |
| [GitHub](https://github.com/joszz/GarageStack/releases) | Update notice | One request a day for the list of releases, and one when you press **Check now** | `UPDATE_CHECK_ENABLED=false` |
| Your browser's push service (Google, Mozilla, Apple) | Push notifications | Each notification, encrypted so only your browser can read it, and `VAPID_SUBJECT` | Leave the VAPID keys empty, or switch push off per device |

A [webhook](WEBHOOKS.md) someone adds under **Settings > Data & API** receives the notifications chosen for it, with the car's VIN and name, at the address entered there. There are none until you add one, everyone who can sign in can, and the address may be on your own network. The secret and the address are stored in the database as they are, so protect its backups.

### Asked by your browser

| Service | For | What it receives | Switch it off |
| --- | --- | --- | --- |
| [OpenFreeMap](https://openfreemap.org) and [OpenStreetMap](https://www.openstreetmap.org) tiles | The basemap | The map tiles your browser shows | Serve your own tiles, see [Basemap](features/MAP.md#basemap) |
| OpenStreetMap, Google Maps, Apple Maps or a map app | Directions to the car | The car's last known position. The provider may also use your own location | Only when you follow a map link |
| [Google Translate](https://translate.google.com) | A recall text in your language | The RDW's public text of that recall | Only when you follow **Translate with Google** |

Requests to the map, lookup and update services identify themselves as `GarageStack/1.0 (+https://github.com/joszz/GarageStack)`, as Nominatim's usage policy asks.

## Security defaults

**Signing in**

- The API requires a login. Sessions are encrypted, HTTP-only, `SameSite=Strict` cookies, and logging out ends the session on the server too.
- Without an identity provider, the login is the MG account's until you set `AUTH_USERNAME` and `AUTH_PASSWORD`.
- Setting `OIDC_AUTHORITY` hands sign-in to your identity provider and switches the password login off, unless `AUTH_PASSWORD_LOGIN_ENABLED=true` keeps it.
- Sign-in attempts are limited per IP address, on top of the global limit.
- API tokens only read. Letting one [send commands](API.md#tokens-that-send-commands) is off until `API_TOKEN_COMMANDS_ENABLED` is set, and such a token ends by itself and never unlocks or opens the car.

> [!IMPORTANT]
> With an identity provider, restrict who may sign in: at the provider, or with `OIDC_ALLOWED_GROUPS` or `OIDC_ALLOWED_EMAILS`. Without that, every account the provider accepts can control the car. See [Restrict who can sign in](AUTHENTICATION.md#restrict-who-can-sign-in).

**The MQTT broker**

- It requires a login, and Docker Compose publishes it on localhost only.
- The optional Home Assistant login reaches only the car's topics, Home Assistant's discovery and GarageStack's own sensor values. See [`HOME_ASSISTANT.md`](HOME_ASSISTANT.md#1-create-the-home-assistant-broker-login).

**The containers and the page**

- Every service runs as an unprivileged user, and Docker Compose starts each container with `no-new-privileges`. For the all-in-one image, pass `--security-opt no-new-privileges:true`.
- Every page carries a strict Content-Security-Policy that allows scripts from GarageStack itself only. See [Security headers](HTTPS.md#security-headers) for keeping it intact behind a proxy.

Found a vulnerability? [`SECURITY.md`](../.github/SECURITY.md) says how to report it.
