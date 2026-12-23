# GarageStack

**A self-hosted dashboard, trip log, charge history and map for your MG.**

[![Latest release](https://img.shields.io/github/v/release/joszz/GarageStack)](https://github.com/joszz/GarageStack/releases/latest)
[![Docker image build](https://github.com/joszz/GarageStack/actions/workflows/docker-publish.yml/badge.svg?branch=main)](https://github.com/joszz/GarageStack/actions/workflows/docker-publish.yml)
[![MIT licence](https://img.shields.io/github/license/joszz/GarageStack)](LICENSE)
[![Website](https://img.shields.io/badge/website-joszz.github.io%2FGarageStack-3b82f6)](https://joszz.github.io/GarageStack/)

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="documentation/screenshots/desktop-dashboard.webp">
  <img src="documentation/screenshots/desktop-dashboard-driving.webp" alt="The GarageStack dashboard while the car drives: its speed and the road under it moving, its tyre pressures and charge, the car following the road on the map, and cards for the battery, range, doors, windows, climate and today's driving" width="1280">
</picture>

GarageStack is a free, open-source web app for **modern MG cars**, the ones built by SAIC Motor such as the MG4, MG5, ZS EV and HS PHEV. It signs in to the SAIC iSmart API, the same backend the official MG iSmart app uses, and turns what your car reports into something worth opening:

- **See the car at a glance.** Fuel, battery, tyre pressures, doors, windows and climate on one live dashboard, with cards that adapt to your hybrid, plug-in hybrid or full electric car.
- **Relive every drive.** Trips are saved automatically, named by where they went and drawn on the map along the roads you took, with heatmaps and the speed limits along the way.
- **Keep a log of every trip.** See where each trip went, mark it as business, commute or private, add notes, and export a month or a year as a spreadsheet.
- **Review charge history.** See completed and ongoing sessions, duration, charging type and state-of-charge readings when the car reports them.
- **Control it from anywhere.** Pre-condition the cabin, lock the car or flash its lights to find it, and see whether the car actually carried the command out.
- **Have it warm when you leave.** Schedule climate for weekday mornings or a one-off trip, with seat heating, the defrosters, and a skip for mild days, or let it learn when you usually leave. Keep it on for up to 40 minutes instead of the car's own 10.
- **Hear about it when something is off.** Push notifications for low tyre pressure, a car left unlocked, rain on its way to an open window, too little charge for tomorrow and more.
- **Fit it into your homelab.** Home Assistant through MQTT discovery, a gethomepage.dev widget, and single sign-on through Authentik, Authelia, Keycloak or any other OpenID Connect provider.
- **Keep it yours.** Everything runs in Docker on your own hardware, as one all-in-one container or a Compose stack. No subscription, and no account needed beyond your MG login.

> **Note:** GarageStack only works with the current MG brand owned by SAIC Motor. It is **not** compatible with classic British-built MG cars (MGB, Midget, MGF, etc.) produced before SAIC's acquisition of the brand. If your car does not use the MG iSmart app, GarageStack will not work with it.

## Screenshots

Every trip on one map, listed by where it went and drawn along the roads you took, over a heatmap of the roads you drive most:

![The map: a month of trips listed by where they went, drawn along the roads between Amsterdam, Haarlem, Almere, Utrecht and Amersfoort over a heatmap of the most driven roads](documentation/screenshots/desktop-map.webp)

And on a phone, with a single trip snapped to the roads and coloured against the speed limits:

<!-- markdownlint-disable MD033 -->

| Dashboard | Map | A single trip |
| --------- | --- | ------------- |
| <img src="documentation/screenshots/mobile-dashboard.webp" alt="The dashboard on a phone" width="240"> | <img src="documentation/screenshots/mobile-map.webp" alt="The map on a phone" width="240"> | <img src="documentation/screenshots/mobile-map-trip.webp" alt="One trip from Amsterdam to Utrecht on a phone, green where it kept to the speed limit and red where it went over" width="240"> |

<!-- markdownlint-enable MD033 -->

The map behind the dashboard, the layout editor, the offline view, the HV battery, the statistics with energy and efficiency, the year in review, the trip log, route editor, charge history, maintenance list, climate schedules, climate kept on longer, settings for each car, walk-away locking, the live drive link, logs, sign-in page and light theme are in the [screenshot gallery](documentation/screenshots/README.md).

**Want to try it?** Read [MG iSmart account and session limits](#mg-ismart-account-and-session-limits) first, because GarageStack and the MG app cannot be signed in to the same account at once, then pick an [installation option](#installation). A single `docker run` is enough to get going.

## Contents

- [Features](#features)
- [MG iSmart account and session limits](#mg-ismart-account-and-session-limits)
- [Prerequisites](#prerequisites) and [Installation](#installation)
- [Updating](#updating), [Monitoring](#monitoring) and [Backup and restore](#backup-and-restore)
- [Push notifications](#push-notifications) and [Walk-away locking](#walk-away-locking)
- [Trip log](#trip-log), [Charge history](#charge-history) and the [Planner](#planner): [Climate schedules](#climate-schedules) and [Maintenance](#maintenance)
- [Dutch registration (RDW)](#dutch-registration-rdw)
- [Homepage dashboard widget](#homepage-dashboard-widget), [Read-only API tokens](#read-only-api-tokens) and [Calendar feed](#calendar-feed)
- [Directions to the car](#directions-to-the-car), [Live drive link](#live-drive-link) and [Map overlays](#map-overlays)
- [Security defaults](#security-defaults), [HTTPS](#https) and [What leaves your network](#what-leaves-your-network)
- [Documentation](#documentation)

## Features

- **Live dashboard** -- Real-time vehicle telemetry displayed as configurable cards. Cards are automatically shown or hidden based on your vehicle type (HEV, PHEV, BEV) and can be reordered or toggled individually in the dashboard's edit mode. The car drawn on the dashboard and the map takes your car's colour, a preset or two colours of your own (Settings > Vehicle > Car colour), and the vehicle type can be set by hand under Settings > Vehicle > Vehicle type when detection gets it wrong. Once the car's last report is a day old, the dashboard says so above the cards, with when it reported, and the data details it opens tell what may have stopped it.
- **Directions to the car** -- Open walking directions to the car's last known location from the dashboard or the car's map marker, on OpenStreetMap or, if you prefer, Google Maps, Apple Maps or a map app on your phone. See [Directions to the car](#directions-to-the-car).
- **Live drive link** -- Send someone waiting for you a link that shows your drive live on a map, without an account. It shows nothing before you set off and ends when you park. See [Live drive link](#live-drive-link).
- **Tyre history** -- Tap a tyre's pressure on the dashboard's car to see a month of daily pressures for all four tyres, and how each one moved against the other three over the last two weeks: a tyre falling behind the others while they hold is a slow puncture, which also sends a notification.
- **Trip history** -- Browse past journeys on an interactive map, each drawn on the roads it took and coloured by speed or by the speed limit, with a heatmap of the roads you drive most. Each trip is saved to the database a few minutes after the car parks. After upgrading from a version that did not save trips, the existing history is saved in the background on the Worker's first start.
- **Phone GPS** -- Fill gaps in recorded car trips with the phone's own GPS: from the installed app, kept on screen in a holder during the drive, or from your own Dawarich instance. Identify trackers by their app/device ID and last-seen time; you can link multiple phones, and GarageStack uses the best match for each trip. See [Phone GPS setup](documentation/PHONE_GPS.md).
- **Trip log** -- Mark each trip as business, commute or private (commutes between your home and work are marked automatically, and so are trips to or from places you save, such as a relative's house), see who drove from the phones on board, add notes, hide a GPS glitch, join two trips a fuel stop split, fix a route the car recorded badly on the map, and export a month or a year as a spreadsheet with the addresses and odometer readings of every trip, in the columns of a Dutch *rittenregistratie*. See [Trip log](#trip-log).
- **Charge history** -- Review completed and ongoing charging sessions with their duration, state of charge, odometer, battery-energy gain and peak power. Expand a session to see charging power plotted over time, plus distance, battery energy used and consumption since the previous charge when readings are available. Sessions are reconstructed from recorded charging-state telemetry, so their history depends on what the vehicle has reported and retained.
- **Maintenance** -- Keep the car's service items (oil, tyres, the yearly inspection, ...) with a distance interval, a time interval or both. GarageStack works out from the odometer and your service log when each one is due, shows the most urgent on the dashboard, and sends a notification when an item reaches 90 % of its interval. Log each service with its date, odometer reading and notes.
- **Dutch registration (RDW)** -- For a car with a Dutch licence plate, a dashboard card with the date the APK runs out and the days left, open recalls with what can go wrong and what the dealer does about it, and whether the car is insured, from the [RDW's open data](https://opendata.rdw.nl). Notifications come for a new recall, the APK a month and a week ahead, and a car with no insurance on record. Off until `RDW_ENABLED=true`; the plate, entered under Settings, is the only thing sent. See [Dutch registration (RDW)](#dutch-registration-rdw).
- **Energy statistics** -- Track daily energy consumption, efficiency (in your chosen unit on a plug-in car, L/100 km on a hybrid), fuel use, electric share, average driving speed, and more, for any period from a week to several years.
- **Year in review** -- A page per year with its distance, trips, driving time and days driven, the longest trip, busiest month and favourite day, the distance per month, every day of the year as a heatmap, where the car went most and what it used in each season. **Share as picture** turns it into an image for a phone's share sheet, or saves it.
- **Remote commands** -- Trigger climate pre-conditioning (normal climate, fan only or front defrost) for 10 to 40 minutes, lock or unlock the car, open the boot, and activate the horn and lights remotely from the dashboard. On a plug-in car also start or stop charging, lock or unlock the charging cable, switch battery heating on or off, set the charging and battery heating schedules, and set the charge current limit and, where the car takes one, the charge target. Unlocking the car, opening the boot, stopping a charge and unlocking the cable ask for a second tap. Each command reports whether the car carried it out, and if it refused, the reason the MG servers gave; one the car never answered says so rather than passing for done. The doors show as locked or unlocked only once the car has carried the command out. Each command sent from the app is logged with the account that sent it.
- **Longer climate** -- The car stops remote climate after 10 minutes by itself. Switching climate on in GarageStack keeps it on for 10, 20, 30 or 40 minutes: the server starts it again each time the car's 10 minutes run out, and the climate card says until when and offers ten minutes more. See [Keeping climate on longer](#keeping-climate-on-longer).
- **Climate schedules** -- Switch climate on at a set time on chosen weekdays, or once, or a set time before the car usually leaves a saved place such as home, learned from its trips. A schedule sets the temperature or mode, how long it stays on (10 to 40 minutes), seat heating and the rear defroster, and can skip mild days by the car's outside temperature, or by the weather forecast when that is switched on. Schedules run on the server, so no browser needs to be open, and each run sends a push notification saying whether the car started climate.
- **Walk-away locking** -- MG cars do not lock themselves when you walk away. Switched on per car, GarageStack locks a car left unlocked after parking, once the car's own reports say you have gone or as soon as your phone moves away from it, and tells you it did. See [Walk-away locking](#walk-away-locking).
- **Push notifications** -- Browser and in-app alerts for key events: engine started, low or high tyre pressure, a slow puncture, low EV battery, low fuel, a weak 12V battery, car left unlocked, doors or windows left open, rain on its way to an open window, frost before the car usually leaves (with a button to defrost first), a plug-in car left unplugged at a saved place, too little charge for the drives you usually make the next day, time for winter or summer tyres, a trip driven while every driver's phone was elsewhere, the car moving while parked, arriving at or leaving a saved place, a charge that finished or stopped early, maintenance coming due, the APK running out or a recall on a Dutch plate, a climate schedule that ran, climate about to stop (with a button to keep it on longer), the messages the official MG app receives, and data that stopped arriving because the MG sign-in failed or the car went quiet. Each device chooses which ones it gets.
- **Homepage widget** -- A read-only API endpoint for the [gethomepage.dev](https://gethomepage.dev) Custom API widget, exposing key vehicle stats at a glance, along with the APK days left, open recalls, the maintenance due next and the last trip.
- **Log viewer** -- The Logs page shows the entries of the API's and the Worker's log files, newest first and older ones loading as you scroll, filtered by service, level and text, with exceptions folded open on request and a live mode that adds what was written every ten seconds. The files themselves stay on the server, one per day (`LOG_RETAINED_FILES`).
- **Full data export** -- Settings > Data & API > Your data downloads everything GarageStack keeps as one zip: per car its trips, drivers, maintenance, schedules, places, tyres and every telemetry reading (as CSV), and your notifications and settings.
- **Diagnostics for a bug report** -- Settings > Data & API > Diagnostics downloads a small anonymized zip to attach to an issue: the version, which parts are on and healthy, the car's type and configuration codes, the last week of readings without positions, and the last week of warnings from the logs. VINs become car-1, car-2, and plates, email and IP addresses, URLs, host names, sign-in names and coordinates are taken out.
- **Calendar feed** -- Subscribe to the APK expiry date, maintenance due dates and the coming climate schedules in Google Calendar, Apple Calendar, Outlook or any other calendar app. See [Calendar feed](#calendar-feed).
- **Read-only API tokens** -- Make a token under Settings > Data & API > API tokens and let a script, a dashboard or a watch read what the app shows, without signing in. A token can only read: it cannot send commands or change anything, and the full data export, the logs and the diagnostics stay with a signed-in session.
- **AI assistants (MCP)** -- GarageStack is a read-only Model Context Protocol server, so an assistant such as Open WebUI on a model you run at home can answer questions about the car: how far you drove last month and at what consumption, when the APK is due, whether a tyre is losing air, where it is parked. It signs in with a read-only API token. See [`MCP.md`](documentation/MCP.md).
- **Home Assistant** -- Your car appears in Home Assistant automatically through MQTT discovery, sharing GarageStack's broker and MG session instead of needing a second integration. GarageStack adds sensors of its own to the car: the APK and its days left, open recalls, the maintenance due next and the last trip. See [`HOME_ASSISTANT.md`](documentation/HOME_ASSISTANT.md).
- **Progressive Web App (PWA)** -- Installable on mobile or desktop for a native app-like experience, complete with a home screen icon and push notification support. Where the browser allows it, GarageStack offers to install itself, and the offer can be turned down for good. It also opens without a connection, in an underground car park or away from home without your VPN: every page then shows what that device last loaded (the dashboard, statistics, the map with its routes, the trip log, charge history, maintenance and climate schedules) and says so and from when, the buttons that need the server (commands, editing, the log viewer) are hidden until it can be reached again, and the directions dialog still offers the coordinates and a `geo:` link for a map app with offline maps. The maps keep their streets too: the app keeps the map tiles it has shown (up to about 150 raster tiles and 400 basemap files, for a month), so the areas you looked at with a signal are there offline. It never downloads areas you have not looked at, which OpenStreetMap's tile policy forbids. The saved pages and the kept tiles are forgotten on signing out. Installing and push need HTTPS, see [HTTPS](#https).
- **Charging stations** -- Overlay nearby EV charging stations on the map, sourced from the [Open Charge Map](https://openchargemap.org) database. Station data is cached in the database for 7 days; on page load the map immediately shows all stations within 100 km of your car that are already cached. Markers show operational status; clicking a marker displays the station name, operator, address, and available connector types with power ratings. Requires a free OCM API key (`OPENCHARGEMAP_API_KEY`). Unlike fuel stations and service areas, charging station tiles are loaded on demand as you browse the map and are not pre-populated by the background Worker.
- **Fuel stations** -- Overlay nearby petrol and diesel stations on the map (HEV and PHEV only; not shown for BEV). Sourced from OpenStreetMap via the Overpass API -- no API key required. POI data is cached in the database for 7 days and pre-populated by the Worker for a 100 km radius around the car's last known position so the overlay is instant on first view.
- **Motorway service areas** -- Overlay motorway service areas and rest stops on the map (all vehicle types). Same DB-backed cache and Worker pre-cache as fuel stations; useful for BEV drivers who often find fast chargers at service areas.
- **Speed cameras** -- Overlay the speed cameras mapped in OpenStreetMap (`highway=speed_camera`), with the limit each one enforces and the kind of camera it is where OSM records them. Same DB-backed cache and Worker pre-cache as fuel stations, off until you switch it on in the map's layer panel, and removable from the deployment with `SPEEDCAMERAS__ENABLED=false` -- see the note on jurisdictions in the Map overlays section.
- **Place names** -- Trips are listed by where they went ("Zwolle to Deventer") instead of by date alone, and the dashboard's location card names the street the car is parked in. Sourced from OpenStreetMap via [Nominatim](https://nominatim.openstreetmap.org) -- no API key required, answers are cached in the database for 90 days, and the whole feature can be switched off under Settings > Map, or for the deployment with `GEOCODING__ENABLED=false`.
- **Snapped trip lines** -- A selected trip is drawn along the roads it was driven on rather than in straight lines between GPS fixes, which also gives a truer distance than the fixes alone. Matched against OpenStreetMap by [Valhalla](https://valhalla1.openstreetmap.de) -- no API key required, snapped trips are cached in the database for 30 days, and it can be switched off in the map's filter panel or for the deployment with `MAPMATCHING__ENABLED=false`.
- **Speed limits** -- The selected trip can be coloured against the limits signposted along it, green within and red above, with how far over it went and over how much of the trip a limit was known. Read from OpenStreetMap's `maxspeed` tags by the same match that snapped the trip, so it costs no extra request and needs no configuration.
- **Themed vector basemap** -- Every map is drawn from OpenStreetMap vector tiles by MapLibre GL, in a dark or light style that follows the interface theme (or in full colour, if you prefer) and with labels in the interface language. Served by [OpenFreeMap](https://openfreemap.org) without an API key, point it at your own tile server if you prefer, and it falls back to raster tiles where WebGL is unavailable.
- **Single sign-on** -- Sign in through your own identity provider (Authentik, Authelia, Keycloak, Pocket ID, Google, and anything else speaking OpenID Connect), with optional auto-login and group or email based access restrictions. A built-in username/password login remains available for installs without a provider. See [`AUTHENTICATION.md`](documentation/AUTHENTICATION.md).
- **Multi-language support** -- Interface available in English, Dutch, Spanish, French, Brazilian Portuguese and European Portuguese. It follows the browser's language until you pick one under Settings, and the choice then follows your account. Push notifications are sent in `NOTIFICATION_LANGUAGE` (`en`, `nl`, `es`, `fr`, `pt` for Brazilian or `pt-PT` for European Portuguese).
- **Region and units** -- Kilometres or miles, Celsius or Fahrenheit, bar, psi or kPa for tyres, L/100 km or miles per UK or US gallon for fuel, a 24-hour or 12-hour clock, and the currency maintenance costs show in. Each one follows the region the browser is in (taken from its time zone, so an English browser in the Netherlands still gets kilometres and 14:05), and can be set by hand under Settings > General > Region and units, as can the region itself, which also sets the date order. Everything is stored in metric and converted only for display, so switching back and forth loses nothing; the trip log's CSV export follows the chosen distance unit and clock. The homepage widget, Home Assistant and the `TYRE_PRESSURE_*_BAR` thresholds stay metric, and notifications use a 24-hour clock.
- **Settings follow you** -- Theme, language, units, the dashboard layout and the map's layers and filters are saved to your account, so every phone, tablet and computer you sign in on looks the same. The theme can also be set to System, which lets each device follow its own light or dark setting. Each browser keeps a copy too, so pages open instantly and the login page keeps your theme and language. After upgrading, the first device to sign in brings its settings along.
- **Grouped settings** -- Settings is divided into General, Vehicle, Map, Phone GPS, Notifications and Data & API tabs. A tab with nothing to set for your car or deployment is left out, and switching tabs keeps unsaved edits.
- **Self-hosted** -- Runs entirely on your own infrastructure via Docker (all-in-one container or Docker Compose). No cloud account or subscription required beyond the SAIC iSmart API.

### Dashboard cards

Cards are shown or hidden automatically based on vehicle type (HEV / PHEV / BEV). You can also reorder and toggle individual cards in the dashboard's edit mode.

| Card | Description | Vehicle types |
| ---- | ----------- | ------------- |
| Fuel Level | Tank level as a percentage | HEV, PHEV |
| Fuel Range | Estimated remaining range | HEV, PHEV |
| EV Battery | State of charge (%) | PHEV, BEV |
| Electric Range | Distance the car estimates it can drive on the battery alone | PHEV, BEV |
| Charging | Charging indicator | PHEV, BEV |
| Odometer | Total distance driven | All |
| 12V Battery | Auxiliary battery voltage, red below the low-12V warning level; opens the last month of where the battery rested each day parked, against that level | All |
| Doors | Lock status and door states; lock, unlock and open the boot, or open and close it on a car with a power tailgate (switched on under Settings > Vehicle) | All |
| Windows | Window and sunroof states | All |
| Sunroof | Sunroof open/closed | All (off by default) |
| Climate | Temperature, seat heating, steering wheel heating, defroster | All |
| HV Battery | State of charge, voltage, current, power (kWh too, with `HV_BATTERY_CAPACITY_KWH` set); on a plug-in car also the charge current limit and the charge target, both settable | All |
| Find My Car | Horn + lights to locate the car | All |
| Lights | Main beam, low beam, sidelights | All |
| Daily Distance | Distance driven today | All |
| Daily Energy | Energy used today (kWh), or fuel burned today (L) on an HEV. On a PHEV the kWh show once `HV_BATTERY_CAPACITY_KWH` is set | All |
| Since Charge | Distance since last charge session. A car that does not report this itself, or reports more than its odometer moved since the charge, gets it worked out from the odometer at the end of its last charge: one a reading caught, one the car says when it ended, or a climb of 2 points or more in the battery level while it stood still. Shown with ≈ | PHEV, BEV |
| Efficiency | Energy consumption in the chosen unit, or fuel consumption (L/100 km) on an HEV | All |
| Speed | Current vehicle speed | All (off by default) |
| Top Speed | Highest speed recorded in the most recent completed trip | All |
| Active Trip | Distance covered in the current trip | All |
| Charge Time | Estimated minutes remaining to charge limit | PHEV, BEV |
| Charging Session | OBC power, cable lock, charging type, last start and end; start or stop charging, lock or unlock the cable, set the charging schedule | PHEV, BEV |
| Battery Heating | Pre-heating status and schedule; switch it on or off, set the schedule | PHEV, BEV |
| Maintenance | The most urgent state of your maintenance items, linking to the maintenance on the Planner | All |
| APK & recalls | The APK expiry date and days left, open recalls with their risk and repair, and the insurance on record, from the RDW | All (only with `RDW_ENABLED` and a plate set) |
| Climate Schedule | When a climate schedule starts climate next | All (off by default) |

### Statistics insights

The Statistics view shows insight cards and charts for a period of its own: the last 7, 30 or 90 days, this or last month, this or last year, or custom dates, picked under **Filters** at the top right, with its dates shown under the title. The map and the charge history offer the same choices, each keeping its own; the map leaves out this and last year and takes custom dates up to 90 days, as it draws every trip. Charts show a point per day up to about three months, per week up to a year, and per month beyond that. A period longer than a month also gets a table of trips, distance and energy per month. The 12V battery chart shows where the battery rested each day: its lowest reading with the engine off (while driving the car holds it near 14 V), against the low-12V warning level, a week or month showing its lowest day. Cards are draggable and individually toggleable.

**Consumption by outside temperature** groups the period's days by their average outside temperature, five degrees to a bar, and shows what the car used per distance on them: L/100 km on a plain hybrid, kWh/100 km on a plug-in car. It shows how much more the car takes in winter. A bar needs at least 5 km of driving on its days, and a longer period, such as this year, fills more of them.

| Insight | Description |
| ------- | ----------- |
| Distance in period | Total distance across all trips in the selected window |
| Avg trip length | Average distance per trip |
| Remote preconditioning | Percentage of snapshots with remote climate active |
| Peak drive time | Hour of day with the most trip starts |
| 12V trend | How far the 12V battery's resting voltage moved: each day's lowest reading parked, the last week's average against the first week's |
| Parking locations | Number of distinct parking spots (rounded GPS) |
| Electric share today | Estimated share of today's driving on electric power (PHEV only) |
| Avg speed | Average moving speed across all GPS points in the period, excluding stopped moments |
| Range on a full battery | What the car would cover on a full battery at the way it was driven: the distance between one charge and the next per percent of battery used, times 100, over the period's charges (BEV only). Pairs too short to read, or far off the rest because a charge went unseen between them, are left out, and at least three are needed |
| Distance per charge | The distance usually driven from one charge to the next, as the middle value over the period's charges, so a charge nobody saw does not pull it up. A plug-in hybrid's includes what it drove on petrol |
| Typical charge | The average battery level the period's finished charges started from and ended at |

---

### Year in review

**Year in review**, a button at the top of the Statistics page, sums up a calendar year from the trip log: the totals, the longest trip, the busiest month, the favourite day to drive, the most days in a row, the distance per month, a heatmap of every day and the five places the car went most (a saved place by its name, anywhere else by its town). On a car with an energy or fuel counter it also shows what the car used per distance in each season. Hidden trips are left out. In January it opens on the year just ended. **Share as picture** draws the year on a card in the browser and hands it to the phone's share sheet, or downloads it where the browser cannot share files; nothing is uploaded.

## MG iSmart account and session limits

> **Important:** The MG iSmart API only allows one active session per account at a time. Logging in anywhere else with the same credentials -- including the official MG app -- will immediately invalidate GarageStack's session, causing telemetry to stop until GarageStack reconnects.

GarageStack needs the vehicle **owner account**: shared or secondary accounts lack the write permissions required to register alarm switches and will fail with error 1100003. So instead of moving GarageStack off the owner account, set up a secondary account for the official MG app to use, and keep the owner account free for GarageStack:

1. Open the MG app and go to **Settings > Account management > Add secondary account** (exact wording varies by region and app version).
2. Invite a second email address and accept the invite on that account.
3. Grant the secondary account access to your vehicle.
4. Sign in to the official MG app with the secondary account, and use the owner account's credentials for `SAIC_USER` / `SAIC_PASSWORD` in GarageStack.

This way the official app runs independently on the secondary account and GarageStack keeps its own session on the owner account.

The same applies to Home Assistant: rather than adding an MG integration there, connect Home Assistant to GarageStack's MQTT broker so both share one session. See [`HOME_ASSISTANT.md`](documentation/HOME_ASSISTANT.md).

---

## Prerequisites

Before installing, make sure the following are available on your host:

- A **64-bit host**: the images are published for `linux/amd64` (Intel and AMD) and `linux/arm64` (Raspberry Pi 4 or 5 with a 64-bit OS, Apple Silicon, ARM servers). Docker pulls the right one by itself. 32-bit ARM (`armv7`) is not supported
- **Docker** 23.0 or later (or Podman with Docker Compose compatibility); the quick start's relative `./garagestack-data` mount needs 23.0
- **Docker Compose** 2.20 or later (bundled with Docker Desktop; on Linux install the `docker-compose-plugin` package) -- required for Option B only
- An **MG iSmart account** with your vehicle already linked in the official app
- Outbound internet access on the host, for the MG servers and the map and lookup services listed under [What leaves your network](#what-leaves-your-network)

---

## Installation

Choose the method that fits your environment.

---

### Option A: All-in-one container (Unraid / homelab)

A single Docker image that bundles every service -- nginx, the .NET API + worker, PostgreSQL, Mosquitto, and the SAIC gateway. No Compose file or external database needed. Ideal for Unraid and similar NAS environments where running multiple containers is inconvenient.

#### Quick start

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

> `POSTGRES_PASSWORD` is omitted -- a strong random password is auto-generated on first start and saved to `/data/.postgres_password`. Pass `-e POSTGRES_PASSWORD=yourpassword` explicitly if you need a known value (e.g. to connect with an external DB tool).
> **HTTPS proxy:** nothing to set. `AUTH_COOKIE_SECURE` defaults to `auto`, which marks the session cookie Secure whenever GarageStack is opened over HTTPS (also behind a TLS-terminating proxy) and keeps a plain-HTTP LAN address working.
> **Logging in:** without further configuration the web login uses your `SAIC_USER` / `SAIC_PASSWORD`. Set `AUTH_USERNAME` / `AUTH_PASSWORD` for separate credentials, so that whoever learns the GarageStack password does not also have your MG account (the log warns at startup until you do), or point GarageStack at your identity provider -- see [`AUTHENTICATION.md`](documentation/AUTHENTICATION.md).
> **Image tags:** `latest` is the newest release: it only gets new code when a release is published, plus a weekly rebuild for security fixes. Pin a version (`0.18.1`) to choose when you update. `edge` follows `main` and gets every merged change before it is released, database migrations included; going back from `edge` to a release is not supported once such a migration has run.

**Unraid:** import `unraid/garagestack.xml` from Community Apps and fill in the variables in the template UI.

See [`docker/all-in-one/README.md`](docker/all-in-one/README.md) for the volume layout and Unraid setup steps, and [`CONFIGURATION.md`](documentation/CONFIGURATION.md) for every variable. Nothing arriving from the car? See [`TROUBLESHOOTING.md`](documentation/TROUBLESHOOTING.md).

---

### Option B: Docker Compose

Separate containers for each service. More flexible -- you can use your own PostgreSQL server instead of the bundled one, and containers update independently. GarageStack itself runs from the published images (`ghcr.io/joszz/garagestack-api`, `garagestack-worker` and `garagestack-frontend`), so nothing is built on your machine; the clone supplies the compose file and the broker's configuration.

#### 1. Clone the repository

```bash
git clone https://github.com/joszz/garagestack.git
cd garagestack
```

#### 2. Create your `.env` file

```bash
cp .env.example .env
```

Then open `.env` and fill in at minimum:

| Variable | Description |
| ---------- | ----------- |
| `SAIC_USER` | MG iSmart account email |
| `SAIC_PASSWORD` | MG iSmart account password |
| `SAIC_REGION` | Region the car is registered in: `eu` (default), `au`, `tr` or `br` -- automatically mapped to the right API endpoint |
| `SAIC_REST_URI` | Optional, only needed for a region not listed above -- set directly to your gateway's endpoint |
| `CORS_ORIGIN` | The URL you open in your browser, e.g. `http://192.168.1.100:8080` |
| `POSTGRES_PASSWORD` | Generate with `openssl rand -hex 32`. Using an external Postgres server instead of the bundled one? Set this to match its existing password. |
| `MQTT_BROKER_PASSWORD` | Generate with `openssl rand -hex 32`. Mosquitto always runs bundled, so this is required either way. |

`docker compose up` refuses to start until both `POSTGRES_PASSWORD` and `MQTT_BROKER_PASSWORD` are set.

Everything else is optional: push notifications, the weather forecast, a Home Assistant broker login, single sign-on, tyre pressure bands, the traction battery's real size, the rate limit and the map's data sources. Every variable, with its default, is in [`CONFIGURATION.md`](documentation/CONFIGURATION.md); sign-in has its own guide in [`AUTHENTICATION.md`](documentation/AUTHENTICATION.md).

#### 3. Start the stack

With the bundled PostgreSQL container:

```bash
docker compose --profile bundled-postgres up -d
```

Using your own existing PostgreSQL server (set `POSTGRES_HOST`, `POSTGRES_PORT`, `POSTGRES_USER`, `POSTGRES_DB`, `POSTGRES_PASSWORD` in `.env` to match):

```bash
docker compose up -d
```

The frontend is served on port `8080` by default (configurable via `FRONTEND_PORT` in `.env`).

**Image tags:** the compose file runs `latest`, the newest release. Set `GARAGESTACK_TAG` in `.env` to pin a version (`0.19.2`) or to follow `main` with `edge`, as described under the all-in-one quick start. To build GarageStack from the clone instead (your own basemap, your own changes), see [Building from source](documentation/CONFIGURATION.md#building-from-source).

---

## Updating

Read the release notes first: anything an upgrade needs from you is listed under **Upgrade Notes** at the top. Database migrations run automatically on startup and only forwards, so to go back to an older version, restore the backup you took before upgrading (see [Backup and restore](#backup-and-restore)). A new PostgreSQL major version is never installed by an update: moving from 18 to the next one means a `pg_dump` from the old version and a restore into a fresh volume on the new one, step by step in [Moving to a new PostgreSQL major version](docker/all-in-one/README.md#moving-to-a-new-postgresql-major-version).

**Docker Compose** runs the published images, so pull the new ones. `git pull` first brings the compose file up to date with them:

```bash
git pull
docker compose pull
docker compose up -d
```

> [!IMPORTANT]
> **Up to v0.19.2 the compose file built GarageStack from the clone; since v0.20.0 it pulls the release images.** Drop `--build` from your update routine. The volumes, the project name and `.env` stay the same, so your data does too. If you build on purpose (your own basemap or code changes), add `docker-compose.build.yml` as described in [Building from source](documentation/CONFIGURATION.md#building-from-source).

**The Compose project name is fixed to `garagestack`.** Compose puts it in front of every volume (`garagestack_postgres_data`), and `docker-compose.yml` sets it, so the folder you run from no longer decides which database you get. An install that started in a folder with another name has its data under that name instead: before you update, run `docker compose ls`, and if the name there is not `garagestack`, add it to `.env`:

```bash
COMPOSE_PROJECT_NAME=mg   # the NAME column of docker compose ls
```

Without it, `docker compose up` stops with "The container name ... is already in use". Don't remove the old containers to get past that: GarageStack would start on new, empty volumes. If that already happened, see [My data is gone after switching](documentation/PREVIEW_BUILDS.md#my-data-is-gone-after-switching).

**All-in-one container:**

```bash
docker pull ghcr.io/joszz/garagestack:latest
docker stop garagestack && docker rm garagestack
# Re-run your original docker run command
```

When a newer release is out, the bottom of the menu says so and links to its release notes. GarageStack asks GitHub once a day; set `UPDATE_CHECK_ENABLED=false` to stop it. An image built from source only knows its own version when you pass one (`APP_VERSION`, see [Building from source](documentation/CONFIGURATION.md#building-from-source)).

### Monitoring

Point an uptime monitor (Uptime Kuma, Home Assistant, ...) at `/api/health` on the web interface's address, for example `http://192.168.1.100:8080/api/health`. It needs no sign-in, and answers `200` while everything works and `503` when something does not, naming each part:

```json
{ "status": "healthy", "checks": { "database": "healthy", "mqtt": "healthy", "worker": "healthy" } }
```

- `database`: the API reaches PostgreSQL.
- `mqtt`: the API reaches the broker it sends car commands through.
- `worker`: the Worker is running and subscribed to the broker. Right after the API starts it reads `degraded` (still `200`) until the Worker's first heartbeat arrives.

The car's side (an MG session that expired, a car out of reach) shows up as the "No data from the car" and "MG sign-in failed" notifications instead. Docker's own healthchecks follow the same signals: the Worker's container turns unhealthy when it loses the broker or the database, and so does the all-in-one container.

---

## Backup and restore

The only data that matters for disaster recovery is your PostgreSQL database (all vehicle telemetry/trip history) and the DataProtection keys used to encrypt login cookies -- losing the keys just logs everyone out, it doesn't lose any vehicle data.

**Docker Compose, bundled Postgres:** back up the database with `pg_dump` via the `postgres` service:

```bash
docker compose exec postgres pg_dump -U garagestack garagestack > garagestack-backup.sql
```

Restore into a fresh database:

```bash
cat garagestack-backup.sql | docker compose exec -T postgres psql -U garagestack garagestack
```

(Replace `garagestack`/`garagestack` with your `POSTGRES_USER`/`POSTGRES_DB` if you customised them.)

**Docker Compose, external Postgres:** the `postgres` service above only exists when started with `--profile bundled-postgres`, so `docker compose exec postgres ...` won't work here -- back up directly against your own server instead, using the same `POSTGRES_HOST`/`POSTGRES_PORT`/`POSTGRES_USER`/`POSTGRES_DB` values you set in `.env`:

```bash
pg_dump -h <POSTGRES_HOST> -p <POSTGRES_PORT> -U <POSTGRES_USER> <POSTGRES_DB> > garagestack-backup.sql
```

Restore the same way, with `psql` in place of `pg_dump`:

```bash
psql -h <POSTGRES_HOST> -p <POSTGRES_PORT> -U <POSTGRES_USER> <POSTGRES_DB> < garagestack-backup.sql
```

Either way, the DataProtection keys live in the `api_dataprotection` named volume -- back it up with the API stopped so nothing is mid-write:

```bash
docker compose stop api
docker run --rm -v garagestack_api_dataprotection:/keys -v "$(pwd)":/backup alpine tar czf /backup/dataprotection-backup.tar.gz -C /keys .
docker compose start api
```

(Volume names are prefixed with the Compose project name -- run `docker volume ls` to confirm yours if it's not `garagestack`.) The `mosquitto_data`, `worker_logs`, and `api_logs` volumes hold disposable/regeneratable data and don't need backing up.

**All-in-one container:** everything lives under the single `/data` bind mount (`garagestack-data/` by default). Stop the container first so nothing is mid-write, then copy the whole directory:

```bash
docker stop garagestack
cp -r garagestack-data garagestack-data-backup
docker start garagestack
```

To restore, stop the container, replace `garagestack-data` with the backup, and start it again.

### Database size

Telemetry older than a year is folded into one row per quarter of an hour, so the database keeps growing, but far more slowly. Saved trips, each day's totals and the latest value of every reading are kept; only the order of events within a quarter of an hour is lost. Compaction cannot be undone, so take a backup first if you want to keep the raw rows. Set `TELEMETRY_FULL_DETAIL_DAYS` to change the period, or to `0` to keep every row. See [Data kept over time](documentation/ARCHITECTURE.md#data-kept-over-time).

---

## Push notifications

GarageStack checks your vehicle's state every 5 minutes and sends both a browser push notification and an in-app notification (bell icon) when any of the following conditions are detected. "Engine started", MG app messages and a failed MG sign-in go out the moment they arrive over MQTT instead. Each alert has a 1-hour cooldown per vehicle to avoid repeated notifications, and goes out once per report from the car: a car that sleeps for days with a soft tyre is reported once, not every hour.

| Alert | Condition |
| ------- | --------- |
| Engine started | Engine transitions from off to running |
| Low tyre pressure | Any tyre below `TYRE_PRESSURE_LOW_BAR` (default 2.2 bar) |
| High tyre pressure | Any tyre above `TYRE_PRESSURE_HIGH_BAR` (default 3.2 bar) |
| Possible slow puncture | One tyre lost `TYRE_PRESSURE_DROP_BAR` (default 0.15 bar) or more that the other three kept, over the last two weeks. Comparing the tyres with each other leaves out the weather, which moves all four together. Sent at most once every three days; tap a tyre on the dashboard's diagram for its history |
| Low EV battery | EV state-of-charge below `LOW_EV_PERCENT` (default 20 %, plug-in vehicles) |
| Low fuel | Fuel level below `LOW_FUEL_PERCENT` (default 15 %, hybrids and plug-in hybrids) |
| Low 12V battery | 12V battery below `AUX_BATTERY_LOW_VOLT` (default 12.0 V) on several polls in a row while the engine is off. Sent once per parking, and again only when the voltage has dropped another 0.3 V since the last warning |
| No data from the car | Nothing reported for `STALE_DATA_HOURS` (default 48 hours): the MG session, the gateway or the car's connection needs a look |
| MG sign-in failed | The gateway could not sign in to the MG account, so no new data arrives (sent once per outage, as it happens) |
| Car left unlocked | `doors/locked = false` while engine is off. With [walk-away locking](#walk-away-locking) on and everything closed, sent only when its lock did not go through |
| Locked when left unlocked | [Walk-away locking](#walk-away-locking) locked the car, and the car confirmed it |
| Door left open | Any door, boot, or bonnet open while engine is off |
| Window left open | Any window open while engine is off |
| Rain on an open window | With `WEATHER_ENABLED`: rain is forecast within the hour where the car is parked with a window open (at least 0.3 mm with a 50 % chance). Sent once per parking |
| Frost before you leave | With `WEATHER_ENABLED`: the car is parked at a saved place it usually leaves at a set time (see [Before you usually leave](#climate-schedules)), that departure is 10 to 14 hours away, the forecast goes down to 2 °C or below before it, and no climate schedule runs in the two hours before it. Sent once per departure, with a **Defrost first** button that books a one-off front defrost 15 minutes before leaving |
| Time for winter or summer tyres | With `WEATHER_ENABLED`: every day of the coming week averages below 7 °C while the car has summer tyres (or nobody said which), or above it while it has winter tyres. Set the tyres under **Settings > Vehicle > Tyres on the car**; the **Fitted** button sets them for you and logs the swap under the maintenance item you chose. All-season tyres get none. Sent at most once per season (60 days) |
| Driven without a known phone | The car has [drivers](#trip-log) with phones, none of their phones travelled in a trip, and every driver has a phone that reported from more than a kilometre from the car while it drove. Sent once the trip's phones have been read (phone fusion), for trips that ended in the last six hours |
| Moved while parked | The car reports a position more than 1.5 km from where it parked, with the engine off: towed, lifted onto a truck, or taken on a ferry. Sent once per parking, with the car's first report after the move (a sleeping car only reports now and then) |
| Arrived at a saved place | The car parks at a home, work or other place with **Notify on arrival and departure** switched on (Settings > Vehicle > Places), judged by the position of the poll it parked in. Not sent for a drive that never left the place it started in |
| Left a saved place | The car drives out of such a place: sent on its first position outside the place's radius, so starting the engine to warm the car up sends nothing |
| Charging complete | Charging stops while the cable is still connected (plug-in vehicles) |
| Charging interrupted | Charging stops because of a fault the car names: the charger, an overheating port, a plug not fully in, or a voltage mismatch (plug-in vehicles; unplugging mid-charge sends nothing) |
| Not plugged in at a place | A plug-in car is left at a saved place with **Remind me to plug in** switched on (Settings > Vehicle > Places), below the charge level set there and without the charger connected. Sent once per parking, about 10 minutes after the car parks, going by the newest state the car sent |
| Charge before you leave | A plug-in car is parked at a saved place it usually leaves at a set time (see [Before you usually leave](#climate-schedules)), that departure is 10 to 14 hours away, the charger is not connected, and the charge is below what the drives of that weekday usually use plus 10 points. The usual use is learned from the trips of the last eight weeks (what three days in four stay under), so it needs three days of driving on that weekday. Sent once per departure, and not after a **Not plugged in** reminder for the same parking |
| Maintenance due | A maintenance item reaches 90 % of its interval, or passes it (checked every 6 hours, 7-day cooldown per item) |
| Open recall | The RDW lists a recall on the car's plate that has not been repaired (once per recall; a recall later reported repaired sends nothing) |
| APK due | The APK runs out within 30 days, and again within 7 days, of the date the RDW has (once each per APK date) |
| APK expired | The APK's last valid day has passed (repeated monthly until the RDW has a new date) |
| No insurance on record | The RDW has no WAM insurance on record for the car (repeated monthly while that lasts) |
| MG app message | The official MG app receives a message, such as an alarm or a reminder (sent as it arrives, once per message) |
| Scheduled climate | A climate schedule ran: climate started, the car refused, or it did not answer (nothing is sent for a run skipped because the car was in use or the day was mild) |
| Climate kept on longer | Climate stops in about 2 minutes, with a **+10 min** button that keeps it on without opening the app (once per end, for every run GarageStack started, a plain 10-minute one too); or climate was to be kept on longer, but the car refused to start it again or did not answer, so it stopped after its 10 minutes |

Two more are summaries rather than alerts, and are off until you switch them on:

| Summary | When |
| ------- | ---- |
| Weekly summary | Monday from 08:00, for Monday to Sunday before: the trips, the distance, and on a plain hybrid the fuel burned and the L/100 km, on a full electric car the kWh and kWh/100 km (a plug-in hybrid's kWh are left out, as its counter comes on a nominal pack) |
| Monthly summary | The 1st from 08:00, for the month before, with the same figures |

Days are counted in the time zone the worker runs in (`TZ`), as the other alerts' are. A period without driving sends nothing, and while no device has switched a summary on, the worker does not send or keep it at all.

Push notifications require VAPID keys to be configured (`VAPID_PUBLIC_KEY` / `VAPID_PRIVATE_KEY`). Without them, alerts still appear in the in-app notification panel. While GarageStack is open in a browser that allowed notifications but is not subscribed to push, the same alerts show up as system notifications too; a subscribed browser gets them through push instead, so nothing arrives twice.

Five alerts carry a button, on Android and in desktop Chrome and Edge (Safari on iOS shows no notification buttons, and tapping the notification opens the app as before):

- **Car left unlocked** has **Lock**, which locks the car without opening the app.
- **Climate stops soon** has **+10 min**, which keeps climate on ten minutes more, as on the climate card.
- **Frost before you leave** has **Defrost first**, which books a one-off front defrost 15 minutes before the car usually leaves.
- **Time for winter tyres** and **summer tyres** have **Fitted**, which sets the tyres on the car and logs the swap under the maintenance item you chose.
- **Maintenance due soon** and **overdue** have **Mark as done**, which logs the service today at the odometer the car reports at that moment, as **Log a service** on the Planner would. A service logged by mistake can be removed from the item's history there.

The notification then says the command was sent or the service logged. When it could not be done (no connection, signed out, the car busy with another command), the app opens instead. The button sends its request from your browser like the app's own buttons, so `CORS_ORIGIN` must match the address you use, as for every command.

Settings > Notifications has a push switch for the device you are on and a per-type checklist for these alerts, which offers only the types the car's drivetrain can produce: the plug-in alerts (low EV battery, charging complete or interrupted, not plugged in, charge before you leave) are left out for a plain hybrid, low fuel for a full electric car, the RDW type (APK, recalls and insurance) wherever `RDW_ENABLED` is off, and the weather types (rain, frost and tyres) wherever `WEATHER_ENABLED` is. Both are kept per device: a type switched off on your phone still reaches your laptop, and still shows up in the notification panel. The weekly and monthly summaries are the other way round: a device gets them, in push and in its notification panel, only once it has switched them on, and **All on** and **All off** leave them as they are. Only the switch turns push on or off; the checklist never asks the browser for permission.

With two or more cars on the account, a **Car** picker above the checklist chooses whether it is for all cars or for one. A type switched off for one car stays on for the others, and a type switched off for all cars stays off for every car, which a car's own list shows as locked. The list for all cars offers every type any of the cars can produce, and a car's own list the types that car can. Like the rest of the checklist, the choice is kept per device, so a phone can mute the doors of one car while a laptop hears about both. A notification that belongs to no car, such as a failed MG sign-in, follows the list for all cars. The summaries are asked for once, for the device, and can then be switched off for a single car. A car that leaves the account takes its own list with it, and once one car is left, the picker goes and that car's own list is merged into the checklist, so what the checklist shows is what applies.

The notification panel (the bell) has a car filter too, with two or more cars: **All cars** or one car, starting on all cars each time it opens. One car shows that car's notifications and those about no car, such as a failed MG sign-in, and **Archive all** and **Delete all** then act on just those. The unread count on the bell keeps counting every car, so nothing goes unseen. With one car there is no filter and nothing changes.

Notification texts are written by the background worker, which has no browser to take a language from, so their language is a deployment setting: `NOTIFICATION_LANGUAGE=en` (default), `nl`, `es`, `fr`, `pt` or `pt-PT`. The web UI's language selection does not affect them.

MG app messages are the exception: they are passed on as SAIC wrote them, in the language of your MG account. Each one is sent once, even though the gateway repeats its latest message every time it starts, because GarageStack remembers which message it last saw. Two kinds are left out: the "vehicle started" message, which the engine started alert already covers, and any message sent more than a day ago, so a new install does not announce whatever the account last received. A message that arrives while the worker is not running is not sent afterwards.

The tyre pressure thresholds (`TYRE_PRESSURE_LOW_BAR` / `TYRE_PRESSURE_GOOD_BAR` / `TYRE_PRESSURE_HIGH_BAR`) also drive the colour-coded dots on the dashboard's vehicle diagram. Set them once in your `.env` (or container environment) to match your vehicle's placarded pressure instead of the app's generic defaults.

To generate a VAPID key pair (requires Node.js):

```bash
npx web-push generate-vapid-keys
```

No Node.js installed? Use a temporary Docker container instead:

```bash
docker run --rm node:lts-alpine npx --yes web-push generate-vapid-keys
```

Copy the public key to `VAPID_PUBLIC_KEY` and the private key to `VAPID_PRIVATE_KEY` in your `.env` file (or as container environment variables). Keep the private key secret -- regenerating it invalidates all existing push subscriptions, requiring users to re-enable notifications in the browser.

Note: "keys left in the car" is not currently supported because the SAIC MQTT gateway does not expose a key-in-vehicle sensor.

---

## Walk-away locking

MG cars do not lock themselves when you walk away: the official app only warns. With **Lock when left unlocked** switched on in Settings > Vehicle, GarageStack locks the car for you.

The car does not report where its key is, so GarageStack goes by what it does report. It locks the car once the car has reported itself unlocked for 5 minutes after parking, with every door, the boot and the bonnet closed. The gateway polls a parked car every 2.5 minutes or so for about 10 minutes after the engine stops, so this usually happens 7 to 10 minutes after you park. A car with a door open is not locked: **Door left open** tells you about it instead.

Two settings change when it locks:

- **Wait after parking** (0 to 60 minutes) holds the lock back longer, for a car you often leave open while unloading. Past about 10 minutes the car no longer reports, so the lock goes by the last state it reported. If you locked it yourself in the meantime, the lock changes nothing.
- **Also lock when my phone walks away** locks as soon as a phone that was at the car is further away than the distance you choose (50 to 1000 m), without waiting the 5 minutes. It needs the phone's position: [Phone GPS](documentation/PHONE_GPS.md) from the installed app while it is open on screen, or a Dawarich tracker linked to the car. Only the first hour after parking counts. It also works the other way: while a phone's newest position is within 30 m of the car, the car is not locked, so sitting in it parked with the engine off does not lock you in. A phone that keeps still often stops sending its position to Dawarich, so a Dawarich position up to 15 minutes old still counts; after that the 5 minutes rule locks the car. The installed app sends one every minute while it is open, even standing still, so its positions count for 3 minutes: closing the app as you leave does not keep the car unlocked. At home with the car right by the house, a phone indoors can count as at the car, and then the lock waits until its position is 15 minutes old.

It locks at most once per parking. When the car confirms the lock, you get **Locked when left unlocked**. When the car refused or did not answer, you get **Car left unlocked** with its **Lock** button instead, and while a lock is still to come, that alert waits for it. Each lock is logged under `GarageStack.Commands`, like the commands sent from the app, and Settings > Vehicle shows when the last one was and why.

## Trip log

**Trip log** in the sidebar lists the saved trips for a month or a whole year, picked under **Filters** at the top right; the period shows under the title. For each trip it shows the date and times, the addresses it left from and arrived at, and the odometer at either end.

GarageStack keeps the log for you, but what it records is only as complete as what the car reported. Check the log before you rely on it, above all trips the car reported no route for and any you hid or joined.

- **Purpose.** Mark a trip as business, commute or private. Choosing the same purpose again clears it. When trips in the period have no purpose yet, one button gives them all the same one; trips that already have a purpose keep it.
- **Places.** Set the places you go to once (under **Settings > Vehicle > Places**, from the **Places** button at the top of the trip log, or click a trip's start or end address to use it). A car has one home, can have several work places, and up to 30 places in all. Every trip between home and a work place is marked as a commute. **Other** places, such as a relative's house, a church or where you have lunch, have a name and a purpose of their own: a trip that ends at one takes its purpose (business, commute or private), and so does one that starts at one and ends at home or work, such as the way back from a relative's house. A trip that ends at no place you saved stays unclassified. Where places overlap, the nearest one counts, home and work included, so a neighbour's house saved beside yours does not label the trips that end at home. A trip between home and work is still a commute whatever other places lie around. This covers the trips already in the log and each new one as soon as it is saved. A trip counts as being at a place when it starts or ends within its radius (250 m unless you change it), so parking down the street or in the office garage still counts. Trips you classified yourself, or deliberately left unclassified, are never changed; an automatic label shows "Automatic", and choosing another purpose overrides it. Moving, changing or removing a place updates the automatic ones. The places are kept per car in GarageStack's own database.
- **Arriving and leaving.** Switch on **Notify on arrival and departure** for a place, and the car parking there, or driving away from it, sends a notification (see [Push notifications](#push-notifications)). It is off for every place until you switch it on, and each device can still leave those two types out.
- **Remind me to plug in.** On a car that plugs in, a place can remind you to plug in: left there below the charge level you choose (10 to 100 %) without the charger connected, the car sends a notification about 10 minutes after parking, once per parking.
- **Who drove.** Name the people who drive the car under **Settings > Vehicle > Drivers**, with the phones they carry: phones with [Phone GPS](documentation/PHONE_GPS.md) from the installed app, and linked Dawarich trackers. A trip one driver's phone travelled in shows they drove it. When two drivers' phones were on board, the trip shows a question mark in the list and its details ask who drove. Choose a driver under a trip's details to set or change it, and choose the same one again to leave it to the phones. **Filters** can list one driver's trips, or those nobody is known to have driven, and the export gets a driver column. Changing or removing a driver updates the trips the phones decided; a driver you chose stays. When every driver's phone reported from more than a kilometre from the car while it drove, and none was on board, a **Driven without a known phone** notification says so, once the trip's phones have been read. That needs phones that report all the time, such as a Dawarich tracker: phone GPS in the app only reports while the app is open.
- **Notes.** Record anything a trip log should say, such as who you visited or why you took another route. Notes save when you leave the field.
- **Hide a trip.** A trip the GPS got wrong, or one that should not count, can be hidden: it leaves the map, the statistics, the dashboard, the totals and the export, and is listed only once **Show hidden trips** is switched on under **Filters**, where **Show again** brings it back. Nothing is deleted.
- **Join two trips.** A short stop, such as filling up on the way to work, splits one drive into two trips. **Join with next trip** (tap twice) makes them one, from the first one's start to the second one's end, with both notes kept. A purpose you chose for either is kept; otherwise it is labelled again from the new ends, so home to the fuel station to work becomes a commute. **Undo join** (tap twice) puts the two trips back as they were before the join; changes made to the joined trip since are lost. Joins made one after another are undone one at a time, the last first.
- **Edit the route.** When the car reported its first position some way down the road, or the line cuts through places you never drove, **Edit route** (the pen on a trip's route preview in the trip log, or under the selected trip on the map) opens the trip on a map of its own. Move the start or the end by tapping the map or dragging the marker, use the parking spot before or after the trip with one tap, and add or remove points in between. Every step can be undone, and **Reset to recorded** goes back to the route as the car reported it. The car's own positions are never moved, only added to, and points you placed are drawn dashed. Saving updates the map, the addresses and the speeds; the distance in the log stays the one the odometer counted. Leaving with unsaved changes asks first.
- **Totals.** The distance per purpose for the period is shown at the top. On a phone only the total shows until you open **Show the purposes**. Click **All trips** for the driving time, the average and longest trip and the average speed, and on a hybrid the fuel used and the average consumption.
- **Trip details.** On a computer the selected trip's details stand beside the list and never reach past the bottom of the window; what does not fit scrolls inside them. On a phone or tablet a trip opens its details in a dialog.
- **GPX.** **GPX** under a trip's details saves its route as a GPX track, for a route planner, a sports app or geotagging photos: every point the route preview draws, with its time and the speed the car reported. It is built in the browser from the route already loaded, so it works offline too.
- **Elevation.** Under the speed chart, a trip's details show its height profile, in metres or in feet with miles, from the height the car's GPS reported along the way. It is read from the recorded telemetry rather than kept with the trip, so trips saved earlier have one too, as long as their telemetry is kept. A GPS height is rough, a few metres either way; readings no road could be at are left out, and a car that reports no height shows no profile.
- **Distance.** A trip counts for the distance on its odometer when the car reported a reading at both ends. Otherwise it counts for the distance along its GPS fixes, which is a little short because the fixes cut corners.
- **Drives nobody saw.** A car the gateway takes to be asleep is polled about once a day, so a drive can pass without a single position: the car is last seen in one place and next in another, with the odometer up by about that far. Such a trip is still saved, marked with a crossed-out eye, and its route is drawn dashed as a straight line between the two places, with the odometer's distance. Joined with a trip the car did report, or filled in by a phone's positions, it loses the mark.
- **Fuel on a hybrid.** On a plain hybrid each trip's details show the fuel it burned and its consumption, from the trip computer's own fuel counter between leaving and parking, and **All trips** adds them up for the period. The counter starts again every day, which a trip past midnight takes in its stride. A trip shorter than 1 km shows no consumption, as there it is mostly rounding. Trips saved before this existed get their figures the next time the Worker tidies up, from the telemetry that is still kept. Other drivetrains count energy on that counter rather than fuel, so they show neither.
- **Addresses** are looked up once through the same OpenStreetMap geocoder as the map, and then kept with the trip for good, so a log exported next year still shows them. With place names switched off (Settings > Map, or `GEOCODING__ENABLED=false`), ends show as coordinates and no lookups are made.
- **Export.** **Settings > Data & API > Trip log** saves a month or a year, hidden trips left out, as a spreadsheet: date, departure and arrival time, from and to address, odometer start and end, distance, on a hybrid the fuel each trip used, purpose, the driver on a car with drivers, and notes. The file follows the interface language: comma-separated in English, and semicolon-separated with decimal commas in Dutch, Spanish, French and Portuguese, so it opens in columns in Excel either way. Addresses that were never looked up are looked up before the file is saved, which can take a while the first time a whole year is exported.

Only trips the Worker has saved can be logged, so the trip being driven, and one finished in the last few minutes, appear once the car has been parked for a while.

---

## Charge history

**Charge history** in the sidebar lists completed and ongoing sessions for a period picked under **Filters** (the last 90 days to begin with, up to a year of custom dates), with their duration, state of charge, odometer reading and peak power. Open a session to see its charging-power curve, where it charged, and the distance and battery energy since the charge before. The kWh figures are the change in the car's own battery reading, not energy drawn from the charger. MG reports them on a nominal 72.5 kWh pack, which is only right for a BEV, so on a plug-in hybrid they show once `HV_BATTERY_CAPACITY_KWH` is set; consumption since the last charge shows on a BEV only. Sessions are rebuilt from recorded telemetry, so they depend on what the car reported and what is kept. A charge no reading caught, such as one on a timer while the car slept, is rebuilt from the start and end times the car reported afterwards and marked with a crossed-out eye: its levels are those just before and after it, and its power is not known. A plain hybrid never charges from a plug and has no charge history.

---

## Planner

**Planner** in the sidebar holds the car's [climate schedules](#climate-schedules) and its [maintenance](#maintenance), each in a section of its own; **Add schedule** and **Add item** sit in the page's header (on a phone, as a calendar and a wrench with a plus in the top bar). Beside them, **Coming up** lists what is next, soonest first: each schedule's next run, the maintenance coming due and, with a [Dutch plate](#dutch-registration-rdw) looked up, the APK. Anything overdue comes first, and a service due by distance alone comes last, at the odometer reading it falls due at. Choosing a schedule or an item there opens it. The [calendar feed](#calendar-feed) puts the same dates in a calendar app.

The old addresses `/climate-schedules` and `/maintenance` open the planner at their section, so bookmarks keep working.

---

## Climate schedules

**Climate schedules**, on the [Planner](#planner), switch the car's climate on at a time you set, so it is warm (or cool) when you leave. They run on the GarageStack server: no phone or browser has to be open.

- **When.** A time on the chosen weekdays, or once, on the next day that time comes round, when no weekday is chosen. The time is kept in the time zone the browser had when the schedule was made, so 07:30 stays 07:30 across daylight saving time.
- **Before you usually leave.** Instead of a set time, a schedule can start 5 to 60 minutes before the car usually leaves one of its saved places (Settings > Vehicle > Places), such as home. GarageStack learns the usual time for each weekday from the trips of the last eight weeks: the car has to have left that place at about the same time on that weekday at least three times, and on at least half of those weekdays. A weekday without such a routine does not run, and the form shows which weekdays have one ("Usually leaves Home: Weekdays 07:40"). It runs only while the car is parked at that place, and follows the routine as it changes: the next run is worked out again every hour. Removing the place switches the schedule off.
- **What.** A temperature (16 to 28 °C), or the fan only, or the front defrost; seat heating for either front seat, and the rear defroster. Seat heating follows what the car's codes say it takes remotely: off and on only on some cars, and not offered on a car MG gives no remote seat heating (the Marvel R, for one), where the climate popup shows the level the car reports instead. How long: 10 to 40 minutes, kept on past the car's own 10 as in [Keeping climate on longer](#keeping-climate-on-longer). A new schedule starts on the car's default length.
- **Only when it is needed.** A schedule can run only below or above an outside temperature: warming the car on cold mornings only, say. The car's own outside temperature from the last three hours decides; without a recent one, the [weather forecast](documentation/CONFIGURATION.md#weather-forecast) for that hour where the car is parked when that is switched on, and otherwise the schedule runs.
- **When it does not run.** Not while the engine runs, not when a schedule before you leave finds the car away from its place, and not when the GarageStack Worker finds it more than 10 minutes late (after a restart, say): a car warmed long after you left is no use, so that run is recorded as missed. A car that answers that it is still busy, as one woken from a long sleep can, is asked again, up to three times. So is a car that answers it could not carry out the start ("please try again later"), 2 minutes apart, so climate can come on a few minutes late.
- **What you hear.** Each run sends a notification saying whether the car started climate, refused, or did not answer. The schedule's card shows the last run and when it runs next, and the optional dashboard card the next start.

Commands sent by hand at the same moment as a scheduled run share the car's one command at a time; see [`ARCHITECTURE.md`](documentation/ARCHITECTURE.md#climate-schedules) for how a run is carried out.

### Keeping climate on longer

MG cars switch remote climate off after 10 minutes, and the MG servers take no longer time. When you switch climate on from the climate card, it offers how long to keep it on: 10, 20, 30 or 40 minutes. GarageStack then starts climate again, in the same mode, each time the car's 10 minutes run out, until the time is up. This runs on the server, so the browser can be closed.

- **The default.** The card starts on `CLIMATE_RUN_MINUTES` (10 unless set, see [`CONFIGURATION.md`](documentation/CONFIGURATION.md#the-car)), or the car's own setting under Settings > Vehicle.
- **Ten minutes more.** While a run goes on, the card says until when, and **+10 min** adds ten minutes, up to 40 from now. About two minutes before climate stops, a notification says so, with the same **+10 min** as a button (where the browser shows notification buttons; Safari on iOS does not). Pressed just after climate stopped, it still starts it again.
- **When it stops early.** Switching climate off in GarageStack ends the run. So does the car reporting climate off well before its 10 minutes are up (switched off in the MG app, say), or the car being driven.
- **When the car says no.** Some cars may take only a few remote starts in a row. A start the car refuses, or does not answer, ends the run with a notification, and the climate card says so for half an hour.

---

## Maintenance

**Maintenance**, on the [Planner](#planner), keeps the car's service items, such as the oil, the tyres or the yearly inspection.

- **Intervals.** Each item has a distance interval, a time interval, or both; with both, it is due at whichever comes first.
- **When it is due.** From the last service you logged and the car's odometer, an item is *OK*, *due soon* once 90 % of its interval has passed, or *overdue*. One without a service logged yet is *not tracked yet*.
- **Logging a service.** Record the date, the odometer reading (the current one is filled in), what it cost and notes. The item's interval starts again from there, and its history is kept.
- **Costs.** Once a service has a cost, the top of the page shows what was spent this year, with last year and the total under it, added up by the year each service was done. Costs are kept as plain amounts and shown in the currency under **Settings > General > Region and units**, which follows the region unless you pick one; changing it relabels the amounts and does not convert them. They are part of the data export.
- **Where it shows.** The dashboard's maintenance card shows the most urgent item, and so do the [Homepage widget](#homepage-dashboard-widget) and [Home Assistant](documentation/HOME_ASSISTANT.md#garagestacks-own-sensors). A notification comes when an item becomes due soon or overdue (checked every 6 hours, at most once a week per item).

---

## Dutch registration (RDW)

For a car with a Dutch licence plate, GarageStack shows what the [RDW](https://opendata.rdw.nl) has on record for it: when the APK runs out, the recalls on the car, and whether it is WAM insured. It is off until the deployment sets `RDW_ENABLED=true`; until then nothing is sent and none of the below appears.

- **The plate.** Enter it under **Settings > Vehicle > Licence plate**, which is drawn as a Dutch plate. Type it with or without dashes: they are placed as the plate has them while you type (`HPK-98-B`, `12-ABC-3`). The plate is kept per car in GarageStack's own database, without the dashes, and **Remove** clears it along with what the RDW said about it.
- **The lookup.** Saving the plate looks it up straight away, so the card fills at once. After that the Worker asks again every `RDW_REFRESH_HOURS` (a day by default). The plate is the only thing sent, to `opendata.rdw.nl`, together with the RDW's own reference codes for the recalls it lists; no key is needed.
- **The card.** The **APK & recalls** card shows the days the APK has left and how many recalls are open. Clicking it shows the APK date, the insurance on record, each open recall with what can happen and what the dealer does about it, the recalls already repaired, and when the RDW was last asked. The recall texts are the RDW's own, in Dutch. A plate the RDW does not know is said so, rather than shown as an error.
- **Notifications.** A new open recall (once per recall: one reported repaired later sends nothing), the APK a month and a week before it runs out and once it has, and a car with no WAM insurance on record. They are listed under [Push notifications](#push-notifications), and can be switched off per device like the other types.

The settings, including an optional Socrata app token for a higher rate limit, are in [`CONFIGURATION.md`](documentation/CONFIGURATION.md#dutch-registration-rdw).

---

## Homepage dashboard widget

GarageStack has a read-only endpoint for the [gethomepage.dev](https://gethomepage.dev) Custom API widget, switched on by setting `WIDGET_API_KEY`. The setup and every field it returns are in [`WIDGET.md`](documentation/WIDGET.md).

---

## Calendar feed

Under **Settings > Data & API > Calendar feed**, **Make a calendar link** gives an address a calendar app can subscribe to. **Add to calendar** opens it in the calendar app of the device you are on; elsewhere, paste the link where the app adds a calendar from a URL (Google Calendar: *Other calendars > From URL*). The calendar holds:

- the APK expiry date, as a whole-day event, when [RDW lookups](#dutch-registration-rdw) are on and the car has a plate;
- each maintenance item's due date, for items with an interval in months (an item due by distance alone has no date to show);
- every climate schedule run of the next two weeks (for a schedule before you usually leave, only its next run, since the routine can change).

The calendar app fetches the feed itself, every few hours or as often as it chooses (Google Calendar can take up to a day), so a change shows up there with that delay. The events are in the language the app was in when the link was made.

The link carries a token that opens this calendar and nothing else: it is no API token and reads nothing more, but anyone who has the link can read these dates, and calendar apps keep it on their own servers. It is shown once. **New link** replaces it (the old one stops working, so re-subscribe with the new one) and **Stop** ends it. If GarageStack sits behind a sign-in proxy (Authelia, oauth2-proxy and the like), let `/api/calendar/feed.ics` through without it: a calendar app cannot sign in.

## Read-only API tokens

To read GarageStack's data from a script, a dashboard or a watch, make a token under **Settings > Data & API > API tokens**. It is shown once: copy it then. Send it with every request:

```bash
curl -H "Authorization: Bearer gs_..." https://garagestack.example.com/api/vehicles
```

A token reads as the account that made it, through the same endpoints the app uses, and it can only read: any request that would change something, send a command or make another token is refused with `403`. The full data export, the server logs and the diagnostics download are refused too: they hold the car's whole history and the services' own records, so they need a signed-in session. The list under Settings shows when each token was last used; revoking one stops it at once. GarageStack keeps only a hash of each token, so a lost one cannot be shown again: revoke it and make a new one.

**The API reference** is at `/api/reference/` on the address you use for GarageStack once `API_REFERENCE_ENABLED=true` is set, and is then also linked under the token list: every endpoint, what it takes and what it answers, and a *Test Request* button that sends a request with your signed-in session. The same description is always at `/api/openapi/v1.json` as an OpenAPI document, readable with the token like any other endpoint, for code generators and other tools:

```bash
curl -H "Authorization: Bearer gs_..." https://garagestack.example.com/api/openapi/v1.json -o garagestack-openapi.json
```

The repository keeps a copy of it, [`documentation/openapi.json`](documentation/openapi.json), and [`API.md`](documentation/API.md) has the rest.

A few things to know before building on a token:

- Tokens do not expire. Revoke the ones you no longer use; an account can hold 20.
- A token is no session, so nothing that ends sessions ends it: logging out, **Sign out other devices**, taking someone out of `OIDC_ALLOWED_GROUPS` or `OIDC_ALLOWED_EMAILS` (or out of the group at your provider) and changing `AUTH_USERNAME` all leave the account's tokens working. Revoke them in Settings first. Once that person can no longer sign in to do it, their tokens can only be removed in the database, see [Removing another account's tokens](documentation/AUTHENTICATION.md#removing-another-accounts-tokens).
- Requests with a token count against the same per-address rate limit as the app (120 a minute by default, `RATE_LIMIT_GLOBAL_PER_MINUTE`), so poll every few seconds at most.
- Live updates (the `/hubs/telemetry` connection the dashboard uses) are not available with a token; poll the REST endpoints instead.
- A Home Assistant [REST sensor](https://www.home-assistant.io/integrations/sensor.rest/) works well with a token, see [`HOME_ASSISTANT.md`](documentation/HOME_ASSISTANT.md#reading-garagestack-with-an-api-token).
- An AI assistant reads the car with a token too, through the MCP server at `/api/mcp`, see [`MCP.md`](documentation/MCP.md).

---

## Directions to the car

Click the directions icon beside the full-map icon in the top-right corner of the dashboard map, or **Directions to car** in the car marker's popup. Both open the same dialog with map options and information about the car's last known location. The first option opens walking directions on [OpenStreetMap](https://www.openstreetmap.org/directions) to the selected car's last known telemetry coordinates, on a phone or desktop, routed by FOSSGIS's OSRM foot router. The map provider uses or asks for your starting location; GarageStack does not ask your browser for it, wake the car or send a command.

The dialog also offers Google Maps and Apple Maps walking directions, a `geo:` link for compatible installed map apps (Organic Maps, OsmAnd and others) and coordinate copying. Apple Maps availability depends on the device, browser and region. A `geo:` link needs a compatible app and may open a pin rather than walking navigation. If automatic copying is unavailable, for example on a plain HTTP LAN page, select and copy the displayed coordinates by hand. Where the browser has a share sheet (most phones, and Chrome and Edge on desktop), **Share location** sends an OpenStreetMap link with a marker on the car to whoever you pick, while the car is parked.

The coordinates are the car's own telemetry, not a phone fix or a historical trip endpoint. They may be old or inaccurate. A displayed vehicle update time is not the time of the GPS fix, which can be older. Directions are unavailable when the car appears to be moving or on an active trip, and until valid coordinates for the selected vehicle are available.

Opening an external map or map app shares the destination coordinates with it. No external directions request is made just by viewing GarageStack. The chosen provider may also use or ask for your location under its own permissions and privacy policy.

---

## Live drive link

The broadcast icon on the dashboard map opens **Live drive link**. **Make a link** gives an address to share or copy, for anyone: whoever opens it sees the car on a map with the route it took since the link was made, its speed and when it last reported, updated every 15 seconds, without signing in. A link made while parked waits, showing nothing, until the car sets off. Once the car parks again the link has ended and shows nothing more, not even where the car stopped. It also ends after the hours chosen (1 to 12), whatever the drive does, and **Stop** ends it at once. A car can have five open at a time.

The address is shown once: only a hash of its token is kept. The token sits after the `#` of the address, which the browser never sends to a server, so it is in no access log; the page sends it in a header. The page asks at most every 15 seconds and the API limits it to 30 requests a minute per IP address. Map tiles come from the same map provider as the rest of the app.

Whoever opens the link has to be able to reach GarageStack: a link made on an address that only works at home, or over your VPN, opens nowhere else. With single sign-on through `OIDC_AUTHORITY` there is nothing to set, the page asks for no sign-in. If GarageStack sits behind a sign-in proxy (Authelia, oauth2-proxy and the like), let `/live`, `/api/live` and the files the page loads (`/assets/`, `/theme-init.js` and the icons) through without it.

## Map overlays

The map view supports eight POI overlay layers: charging stations, fuel stations, motorway service areas, speed cameras, car parks, car washes, air pumps and garages. All data is cached in the database and served instantly on subsequent visits. Open the **Filters** panel (sliders icon, top-right of the map) to toggle each layer and adjust filters.

### Basemap

The map underneath every overlay is drawn from OpenStreetMap vector tiles by [MapLibre GL](https://maplibre.org), served by [OpenFreeMap](https://openfreemap.org) -- no API key required.

- The basemap follows the interface theme: a dark style in the dark theme, a light one in the light theme, switching without a page reload. Turn on **Colourful maps** in Settings to show every map in full colour instead, whatever the theme. The setting covers every map in the app, the dashboard's location card included.
- Labels follow the interface language, so the same map reads "Duitsland" in Dutch and "Germany" in English. Names come from OpenStreetMap's own `name:<language>` tags and fall back to the local name where no translation exists.
- The renderer (about 1.5 MB) is downloaded only when a page with a map opens, and is deliberately kept out of the service worker's precache so an install does not pay for it up front.
- A browser without WebGL, or a tile server that cannot be reached, falls back to the classic OpenStreetMap raster tiles automatically.
- To serve the basemap yourself (your own OpenFreeMap or any MapLibre style), build the frontend image with `--build-arg MAP_STYLE_DARK=...`, `--build-arg MAP_STYLE_LIGHT=...` and `--build-arg MAP_STYLE_COLORFUL=...`, and add that host to `connect-src` and `img-src` in `frontend/nginx-security-headers.conf` -- the Content-Security-Policy only allows the hosts listed there.

### Charging stations

Requires a free [Open Charge Map](https://openchargemap.org/site/develop) API key (`OPENCHARGEMAP_API_KEY`).

- Markers show operational status at a glance.
- Clicking a marker shows the station name, operator, address, and available connectors with power ratings.
- **Power filter** -- a dual-handle slider lets you restrict results to a specific kW range (e.g. 50-150 kW for fast DC only). The filter is applied client-side from the local cache; no new API call is made when you move the slider. Set the upper handle to the maximum (350+) to remove the upper limit.
- Tile data is loaded on demand as you browse the map and cached for 7 days. The Worker does not pre-populate charging tiles.
- Available for BEV and PHEV vehicles only; hidden for HEV.

### Fuel stations (HEV and PHEV only)

Sourced from OpenStreetMap via the free [Overpass API](https://overpass-api.de) -- no API key required.

> **Performance note:** Fetching data from the Overpass API for uncached map tiles can be slow -- a single tile request may take anywhere from a few seconds to over 30 seconds depending on Overpass server load and the density of POIs in the area. The background Worker pre-populates a 100 km radius around your car's position on startup and every 6 hours, so that area loads instantly. Outside that radius, each newly-visible tile triggers an on-demand Overpass fetch; expect a visible delay until it is cached. Subsequent visits load from the database with no external call.

- Shows petrol and diesel stations from OSM data. Accuracy and completeness depend on OSM coverage in your area.
- **Brand filter** -- select one or more brands (e.g. BP, Shell, Total) from the Filters panel. Only stations with a matching `brand` or `operator` OSM tag are shown; untagged stations are hidden when any filter is active. The filter is applied client-side with no additional API call.
- The Worker pre-populates a 100 km radius around your car's last known position every 6 hours, so the layer loads instantly on first view without hitting Overpass.
- If Overpass answers that it is busy (429, 503 or 504), GarageStack waits as long as Overpass asks (its `Retry-After`) before asking again, and shows the cached data in the meantime. The same goes for every other service GarageStack asks.
- Tile data is cached for 7 days. Zooming or panning to a new area triggers on-demand fetching for uncached tiles.
- Hidden for BEV vehicles (petrol stations are not relevant).

### Motorway service areas

Sourced from OpenStreetMap (`highway=services`) via the Overpass API -- no API key required.

- Shows motorway service areas and rest stops.
- Available for all vehicle types; useful for BEV drivers because many service areas have fast-charger banks.
- Same DB-backed cache and Worker pre-population as fuel stations. The same Overpass slowness applies for uncached tiles outside the pre-populated radius -- see the note in the Fuel stations section above.

### Speed cameras

Sourced from OpenStreetMap (`highway=speed_camera`) via the Overpass API -- no API key required.

- Shows the cameras OSM holds a position for, all vehicle types. A marker's popup names the limit the camera enforces (`maxspeed`), the kind of camera (fixed, mobile site, average speed check, red light) and its operator, as far as the node is tagged for them. Coverage and accuracy are whatever OSM's mappers have entered.
- Off by default. **The map's layer panel > Speed cameras** switches it on.
- Positions on a map, not warnings: GarageStack is a dashboard of the car's state, and nothing here alerts you to a camera ahead while driving.
- Several countries restrict pointing a driver at camera positions, France and Germany among them. Set `SPEEDCAMERAS__ENABLED=false` to remove the layer from the deployment: the toggle then disappears from the layer panel, the endpoint serves nothing, and the Worker fetches no camera data either.
- Same DB-backed cache and Worker pre-population as fuel stations. The same Overpass slowness applies for uncached tiles outside the pre-populated radius -- see the note in the Fuel stations section above.

### Car parks, car washes, air pumps and garages

Sourced from OpenStreetMap via the Overpass API -- no API key required. Four layers of their own in the map's layer panel, all off by default and offered to every car.

- **Car parks** shows multi-storey and underground car parks, park and ride, and car parks with a name (`amenity=parking`), none that is closed to the public. The many small unnamed lots a city holds are left out, as they would bury the map. A popup names the kind of car park, whether it charges, its height limit (`maxheight`) and its spaces, where OSM has them.
- **Car washes** (`amenity=car_wash`), with self-service and automatic washes marked.
- **Air pumps** (`amenity=compressed_air`, and fuel stations tagged `compressed_air=yes`), for topping up the tyres after a low tyre pressure alert.
- **Garages**: car repair shops and tyre shops (`shop=car_repair`, `shop=tyres`), with their brand, so an MG dealer that is mapped as one says so.
- Same DB-backed cache as the other layers, but not pre-populated by the Worker: a tile is looked up the first time the map shows it with the layer on, to keep the load on the shared public Overpass instance down. The first look at a new area can therefore take a moment.

### Place names (reverse geocoding)

Sourced from OpenStreetMap via [Nominatim](https://nominatim.openstreetmap.org) -- no API key required.

- The trip list leads with the route ("Zwolle to Deventer", or one city for a round trip) and moves the date into the line below it. Until the names arrive, the row shows a placeholder; if geocoding is off or unavailable, it keeps showing the date, exactly as before.
- The dashboard's location card and the car's map popup show the street and city the car is standing in.
- Answers are cached in PostgreSQL for 90 days, keyed by a coordinate grid and by language, so the same parking spot is looked up once. "Nothing mapped here" is cached for a day, since OSM coverage grows.
- The public Nominatim instance allows about one request per second, so a request resolves at most three new coordinates and the browser asks again for the rest; a cold trip list fills in over a few seconds and is instant from then on.
- Names follow the interface language, so switching between English, Dutch, Spanish, French and Portuguese looks the places up again in that language.
- **Settings > Map > Show place names** turns the whole thing off (it is on by default). Off, trips are listed by date, the location card shows no address, and no coordinates leave the browser.
- Set `GEOCODING__ENABLED=false` to switch it off for the whole deployment instead, or point `GEOCODING__BASEURL` at your own Nominatim instance.

### Snapped trip lines (map matching)

Telemetry arrives as GPS fixes tens of seconds apart, so a trip drawn straight from them cuts every corner and runs through buildings. Selecting a trip sends its fixes to [Valhalla](https://valhalla1.openstreetmap.de) -- the router behind OpenStreetMap's own directions -- which answers with the roads underneath them. No API key required.

- Only the selected trip is snapped. The raw line is drawn immediately and replaced when the answer lands, so the map never waits.
- The pill at the top of the map shows the snapped distance, which is the better figure: the straight-line distance through the fixes is always short by the corners it cut.
- The speed overlay follows the snapped line too, so its colours sit on the route that was driven.
- A trip with a hole in its telemetry (the gateway stopped publishing for a while) is matched in parts and stitched back together, with the hole left as the straight jump it always was. Valhalla refuses a trace containing a jump wider than 10 km, which is exactly what such a hole looks like.
- A match whose length no longer resembles the fixes it came from is discarded and the raw line kept: with sparse fixes a router can return a plausible route that is not the one taken.
- Snapped trips are cached in PostgreSQL for 30 days, keyed by a hash of the fixes, so a trip is matched once however often it is selected. "These fixes snap to nothing" is cached for a day.
- **The map's filter panel > Snap to roads** turns it off (it is on by default), and trips are then drawn from their raw fixes as before.
- Set `MAPMATCHING__ENABLED=false` to switch it off for the whole deployment instead, or point `MAPMATCHING__BASEURL` at your own Valhalla instance.

### Speed limits

The matcher also answers with the limit on each stretch of road it snapped the trip onto, from OpenStreetMap's `maxspeed` tags. **The map's filter panel > Speed limits** colours the selected trip against them: green within the limit, red above it, grey where OSM holds no limit. The legend adds how far over the limit the trip went, and over how much of its distance a limit was known at all. It needs no extra configuration, and no request beyond the one that snapped the trip.

Two things it cannot know, which the legend and its tooltip say rather than hide:

- **Not every road has a limit in OSM.** The share of the trip where one is known is shown, and a trip over nothing but untagged roads keeps its ordinary colour instead of drawing entirely grey.
- **Conditional limits are not in the data.** A Dutch motorway signed 100 by day and 130 at night is tagged 100, so a night drive there reads as over the limit. The same goes for variable-limit sections.

A reading counts as over the limit only past 5 km/h above it: speedometers read high by a few percent by design, and a fix is a spot sample rather than an average over the stretch it covers.

---

## Security defaults

- API routes require login.
- Sign-in goes through your own identity provider when `OIDC_AUTHORITY` is configured, which also disables the built-in password login unless you keep it on with `AUTH_PASSWORD_LOGIN_ENABLED=true`. Without a provider, the built-in login reuses the configured MG account credentials unless `AUTH_USERNAME`/`AUTH_PASSWORD` are set. Full reference: [`AUTHENTICATION.md`](documentation/AUTHENTICATION.md).
- Sessions are encrypted, HTTP-only, `SameSite=Strict` cookies. Logout revokes the session server-side, not just the client-side cookie.
- With an identity provider, restrict who may sign in -- at the provider itself or with `OIDC_ALLOWED_GROUPS` / `OIDC_ALLOWED_EMAILS`. Without a restriction, every account the provider accepts can sign in and control the car.
- Login endpoints are rate-limited per IP address on top of the global limit.
- MQTT now requires credentials and ACLs, and broker exposure defaults to localhost-only in Docker Compose.
- The optional Home Assistant broker login can only use the car's `saic/#` topics and read Home Assistant discovery and GarageStack's own sensor values (`garagestack/#`), so it cannot publish fake discovery configs or reach anything else on the broker.
- Every service runs as an unprivileged user, and Docker Compose starts each container with `no-new-privileges`, so nothing inside can climb back to root through a setuid program. The all-in-one image takes the same option: `--security-opt no-new-privileges:true`.
- The frontend sends a strict Content-Security-Policy with every response, which allows scripts only from GarageStack itself. See [Behind a reverse proxy or CDN](#behind-a-reverse-proxy-or-cdn) for keeping it intact.

### What leaves your network

GarageStack runs on your own hardware, but a few features ask public services for what they know. Each one is listed here with what it sends, and each one except the MG servers can be switched off or left unopened.

| Service | Asked by | What it receives | Switch it off |
| ------- | -------- | ---------------- | ------------- |
| MG / SAIC iSmart API | the gateway | Your MG login, and the commands you send the car | Cannot be: it is where the car's data comes from |
| [Nominatim](https://nominatim.openstreetmap.org) (place names) | the API | The coordinates of a trip's ends, or of where the car is parked, and the interface language | Settings > Map > Show place names, or `GEOCODING__ENABLED=false` |
| [Valhalla](https://valhalla1.openstreetmap.de) (snapped trips, speed limits) | the API | The GPS fixes of the trip you select on the map | The map's filter panel > Snap to roads, or `MAPMATCHING__ENABLED=false` |
| [Overpass](https://overpass-api.de) (fuel stations, service areas, speed cameras) | the API and the Worker | The map tiles being looked at, and the ones around the car (0.5° squares, not the car's position) | Turn the layers off; `SPEEDCAMERAS__ENABLED=false` removes the camera layer |
| [Open Charge Map](https://openchargemap.org) (charging stations) | the API and the Worker | The map tiles being looked at, and your OCM key | Leave `OPENCHARGEMAP_API_KEY` empty |
| [RDW open data](https://opendata.rdw.nl) (APK, recalls, insurance) | the API and the Worker | The licence plate, and the RDW's own codes for the recalls it lists | Off until `RDW_ENABLED=true` |
| [Open-Meteo](https://open-meteo.com) (weather forecast) | the Worker | Where the car is parked, rounded to about a kilometre, at most once an hour per spot | Off until `WEATHER_ENABLED=true` |
| [GitHub](https://github.com/joszz/GarageStack/releases) (update notice) | the API | One request a day for the latest release | `UPDATE_CHECK_ENABLED=false` |
| [OpenFreeMap](https://openfreemap.org) and [OpenStreetMap](https://www.openstreetmap.org) tiles (the basemap) | your browser | The map tiles your browser shows | Serve your own tiles, see [Basemap](#basemap) |
| OpenStreetMap, Google Maps, Apple Maps or a compatible map app (directions to the car) | your browser, only when you follow a map link | The car's last known destination coordinates; the chosen provider may also use your starting location | Do not open an external map link |
| Your browser's push service (Google, Mozilla, Apple) | the Worker | Each notification, encrypted so only your browser can read it, and `VAPID_SUBJECT` | Leave the VAPID keys empty, or switch push off per device |

Requests to the map, lookup and update services identify themselves as `GarageStack/1.0 (+https://github.com/joszz/GarageStack)`, as Nominatim's usage policy asks. Apart from what the table lists, the car's telemetry, its trips, your notifications and your settings stay on your server, unless you connect something to it yourself, such as Home Assistant, or an AI assistant whose model runs in the cloud (see [`MCP.md`](documentation/MCP.md#privacy)).

### HTTPS

GarageStack serves plain HTTP, which is all it needs on your own network, except for three things browsers keep for secure pages: push notifications, installing it as an app, and the service worker behind both. Browsers count `http://localhost` as secure, but not `http://192.168.1.100:8080`. To use those on your phone, give GarageStack an `https://` address: put it behind a reverse proxy that terminates TLS (examples below), or reach it through a VPN that provides HTTPS certificates. Over plain HTTP, Settings > Notifications says why push is not available.

### Reverse proxy examples

Point the proxy at the web interface (`http://<host>:8080` by default, the frontend container or the all-in-one container), then set `CORS_ORIGIN` to the new address, for example `CORS_ORIGIN=https://garage.example.com`. Live updates use a WebSocket on `/hubs/`, so the proxy must pass WebSocket upgrades through. The session cookie is marked `Secure` automatically once the browser uses HTTPS (`AUTH_COOKIE_SECURE=auto`, the default).

**Caddy:**

```caddy
garage.example.com {
    reverse_proxy 192.168.1.100:8080
}
```

**Traefik** (file provider; WebSockets need no extra setting):

```yaml
http:
  routers:
    garagestack:
      rule: Host(`garage.example.com`)
      entryPoints: [websecure]
      tls:
        certResolver: letsencrypt
      service: garagestack
  services:
    garagestack:
      loadBalancer:
        servers:
          - url: http://192.168.1.100:8080
```

**Nginx Proxy Manager:** add a Proxy Host for `garage.example.com` that forwards to `http`, `192.168.1.100`, port `8080`, with **Websockets Support** switched on and a certificate requested on the SSL tab.

Every proxy in front of the API (yours, and with Compose the frontend container) is trusted by default as long as it has a private address, so visitors are told apart for the login rate limit without further setup. The catch is that anything else on your LAN is believed the same way and could claim to be a new visitor on every sign-in attempt, so in that default sign-ins are also capped per device in front of the frontend container (30 per 5 minutes; a household behind one proxy shares that). To close the gap, list each proxy in `ForwardedHeaders__TrustedProxies__0`, `__1`, ... (see [CONFIGURATION.md](documentation/CONFIGURATION.md)): then only those are believed and the extra cap is off. The frontend container is one of them, and when your proxy reaches it over a Docker network, list that network as a range (`172.18.0.0/16`) rather than single addresses, which change when a container is recreated.

### Behind a reverse proxy or CDN

- **Let GarageStack's security headers through.** A proxy that sets its own `Content-Security-Policy`, `X-Frame-Options` or `Permissions-Policy` replaces GarageStack's rather than adding to them. A Traefik headers middleware does this, for example. The page then runs without its script restrictions. Leave those three headers out of whatever headers the proxy adds for GarageStack; transport headers such as HSTS are fine.
- **Give the two downloads time.** The data export and the diagnostics (Settings > Data & API) are built whole before their first byte goes out, which can take more than a minute with a long history. GarageStack's own nginx waits up to ten minutes for `/api/export` and `/api/diagnostics`; a proxy in front that gives up sooner (nginx and Nginx Proxy Manager wait one minute by default) answers `504` instead. Raise its read timeout for those two paths, with `proxy_read_timeout 600s;` in nginx or Nginx Proxy Manager's advanced tab.
- **On Cloudflare, switch Rocket Loader off for this host** (Speed > Optimization, or a Configuration Rule). It rewrites every script on the page and delays the one that applies the stylesheet, which wastes the stylesheet preload and fills the console with warnings. With GarageStack's policy in place it is blocked outright. Cloudflare's injected Web Analytics beacon and bot-detection script are blocked by the policy too, so switch those off for the host if you would rather not see the console reports.

---

## Documentation

For running GarageStack:

- [`TROUBLESHOOTING.md`](documentation/TROUBLESHOOTING.md): no data, a failed MG sign-in, a missing trip or charge, and a container that will not start
- [`CONFIGURATION.md`](documentation/CONFIGURATION.md): every setting, with its default
- [`AUTHENTICATION.md`](documentation/AUTHENTICATION.md): single sign-on, the built-in login, and provider examples
- [`API.md`](documentation/API.md): the REST API and its reference page, for scripts and integrations
- [`HOME_ASSISTANT.md`](documentation/HOME_ASSISTANT.md): the car in Home Assistant, through MQTT or an API token
- [`MCP.md`](documentation/MCP.md): let an AI assistant answer questions about the car, through the read-only MCP server
- [`PHONE_GPS.md`](documentation/PHONE_GPS.md): fill recorded car trips with phone GPS from the app or Dawarich
- [`WIDGET.md`](documentation/WIDGET.md): the gethomepage.dev widget
- [`docker/all-in-one/README.md`](docker/all-in-one/README.md): the all-in-one image and Unraid
- [Screenshots](documentation/screenshots/README.md) of the main pages

For working on it:

- [`CONTRIBUTING.md`](.github/CONTRIBUTING.md): setting up, tests, and adding a language
- [`ARCHITECTURE.md`](documentation/ARCHITECTURE.md): how the services fit together
- [`DEMO.md`](documentation/DEMO.md): the app on sample data, without a car, also from a script or an AI agent
- [`DEV_CONTAINER.md`](documentation/DEV_CONTAINER.md): the ready-made development environment, in GitHub Codespaces or on your own Docker
- [`AGENTS.md`](AGENTS.md): the settled rules, for coding agents and people alike
- [`STYLE_GUIDE.md`](documentation/STYLE_GUIDE.md): the logo, colours, components and writing style, also shown on the [brand page](https://joszz.github.io/GarageStack/brand.html)
- [`RELEASING.md`](documentation/RELEASING.md): versions, tags and release notes
- [`PREVIEW_BUILDS.md`](documentation/PREVIEW_BUILDS.md): throwaway `pr-<number>` images for testing a fix on someone else's car, and how to run one
- [`ACCESSIBILITY.md`](.github/ACCESSIBILITY.md) and [`SECURITY.md`](.github/SECURITY.md), which also says how to report a vulnerability

What changed in each version is on the [releases page](https://github.com/joszz/GarageStack/releases).

---

> **Development note:** This project was built with AI-assisted development (Claude Code). All code was reviewed, directed, and validated by a human developer throughout - AI acted as a coding assistant, not an autonomous agent.
