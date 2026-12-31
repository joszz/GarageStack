# Screenshots

The main pages of GarageStack, on a desktop and on a phone, and the states the menu's status buttons can show. They were taken in [demo mode](../DEMO.md), so the car, its trips and the addresses are sample data. [Taking new ones](#taking-new-ones) says how they are made and kept up to date.

## Desktop

### Signing in

![The sign-in page: a card with the GarageStack logo, a username and a password field, a Remember me switch to stay logged in for 30 days, and the Log in button](desktop-login.webp)

### Dashboard

![The dashboard: the car on the road with its speed, tyre pressures, temperatures and charge, a map of where it is, and cards for the battery, range, doors, windows, climate and today's driving](desktop-dashboard.webp)

### New Year theme

![The dashboard in the New Year theme: midnight blue with gold, fireworks bursting over the cards, a skyline behind them and a countdown to 2027 in the menu](desktop-dashboard-new-year.webp)

### Driving

An animation of a few seconds, at the top of the project's README: the demo car driving on along the road, its speed changing, the road under it scrolling, and the car and its route moving on the map.

![The dashboard while the car drives: its speed and the road under it moving, and the car following the road on the map, its route drawn behind it](desktop-dashboard-driving.webp)

### The map behind the dashboard

![The dashboard with the car's map across the whole page and on under the frosted menu: the overview and the cards float over it, and the car is drawn where it is parked, in the spot the location card would take](desktop-dashboard-map-backdrop.webp)

### Doors, boot and a window open

![The dashboard of a parked car with its driver's door, a rear door, the tailgate and the passenger's window open: the overview draws the car with the doors and tailgate standing open and the window lit up amber, and the Doors and Windows cards say they are open](desktop-dashboard-open.webp)

### Changing the layout

![The dashboard in edit mode: every card has a handle to drag it and a button to hide it, and Reset sits beside Done in the page header](desktop-dashboard-edit.webp)

### Without a connection

![The dashboard with no connection to GarageStack: a notice above the cards says the page shows what this device last loaded, and the Refresh button is gone](desktop-dashboard-offline.webp)

### High-voltage battery

![The HV Battery dialog of the electric car: the energy in the pack, its capacity, voltage, current and power, the energy used since the last charge, the charger state, the charge current limit buttons and the charge target slider](desktop-hv-battery.webp)

### Map

![The map: a month of trips listed by where they went, each leaving from where the one before it ended, drawn along the roads from Amsterdam to Haarlem, Almere, Utrecht, Amersfoort, The Hague and Delft over a heatmap of the most driven roads](desktop-map.webp)

### A single trip

![One trip from Amsterdam to The Hague, snapped to the roads and coloured green where it kept to the speed limit, red where it went over and grey where OpenStreetMap knows no limit, with a legend summing up how much of it was over](desktop-map-trip.webp)

### Statistics

![The statistics: insight cards for the month's distance, average trip length, energy used, efficiency, remote preconditioning, peak drive time, 12V trend, parking spots, average speed, range on a full battery, distance per charge and typical charge, above charts of the EV battery and the tyre pressures](desktop-statistics.webp)

### Energy and efficiency

![Further down the statistics: the energy used per day in kWh as bars, with the efficiency in kWh/100 km as a line over them](desktop-statistics-energy.webp)

### Year in review

![The year in review: the year's distance, trips, driving time and days driven, its longest trip, busiest month, favourite day and most days in a row, above the distance per month as bars and the days the car was on the road](desktop-year-review.webp)

### Trip log

![The trip log: the month under the title with a filters button beside it, totals per purpose, a compact list of trips with their purpose, times, addresses and distance, and beside it the selected trip's details with its route on a map](desktop-trip-log.webp)

### Editing a trip's route

![The route editor: a trip from Amsterdam to Schiphol on a map with green start and red end markers, and beside it the distance, the addresses, the choice of moving the start, the end or points in between, and Undo, Reset to recorded, Cancel and Save](desktop-trip-edit.webp)

### Charge history

![The charge history: totals for the sessions, the battery energy gained and the time spent charging over the last 90 days, above a compact list of sessions with their times, duration, charge levels, peak power and energy, and beside it the selected session's details with where it charged on a map and its figures](desktop-charge-history.webp)

### Planner

![The planner: across the top the next seven days with the forecast, the climate runs and a reminder on their days, under it Coming up listing the overdue service first, and below those the climate schedules, with a Skip button for the next run, and the maintenance items](desktop-planner.webp)

A climate schedule can start a while before the car usually leaves a saved place, learned from its trips.

![A climate schedule set to start before the car usually leaves: Before I usually leave chosen, leaving from Home, a slider set to 15 minutes, and under it the weekday times the car usually leaves home](desktop-climate-schedule-departure.webp)

### Keeping climate on longer

The car stops remote climate after 10 minutes by itself. Switching climate on offers how long to keep it on, from 10 to 40 minutes, and GarageStack starts it again each time the car's 10 minutes run out.

![The climate dialog with climate being switched on: the mode chips, then chips for 10, 20, 30 and 40 minutes with 30 chosen](desktop-climate-run-length.webp)

![The climate dialog during a run: a row saying climate is kept on until the run ends, with a +10 min button beside it](desktop-climate-run.webp)

### Settings

![The settings dialog on its General tab, with tabs for Vehicle, Map, Phone GPS, Notifications and Data & API, and a small picture of each theme to choose from, then the dashboard, language and region settings](desktop-settings.webp)

### Settings for each car

![The Vehicle tab of the settings: which car is drawn, its colour, its type as the gateway reports it, and the switches for what it is fitted with, such as a power tailgate](desktop-settings-vehicle.webp)

### Following a live drive

![Someone following a drive from a live drive link, without signing in: the car on the map, its speed and when it last reported](desktop-live-trip.webp)

### Live drive link

![The Live drive link dialog: how long the link may stay open, Make a link, the address to copy, and the open links with Stop](desktop-live-trip-link.webp)

### API tokens and webhooks

![The Data & API tab of the settings: making an API token, read only or with commands, the address for AI assistants, and the webhooks with when the last message arrived](desktop-settings-data.webp)

### Walk-away locking

![Lock when left unlocked switched on in the Vehicle tab, with when it last locked the car and why, then when to lock: the wait after parking, and the phone walking away with its distance from the car](desktop-settings-auto-lock.webp)

### Logs

![The log viewer showing the Worker's entries: trips saved, phone GPS added to a trip, a commute arrival, an RDW notification, and a climate command the car refused while busy, then accepted](desktop-logs.webp)

### Notifications

![The notifications dialog on its Active tab, beside an Archived tab: each notification with its icon, title, text and date, a button to archive it and one to delete it, and Archive all and Delete all at the bottom](desktop-notifications.webp)

### Connection

![The Connection dialog: the car online and when it was last seen online, then the links between the car and the page: the gateway signed in to the MG account, the GarageStack server reachable and live updates connected](desktop-connection.webp)

### How fresh the data is

![The Data dialog a day and more after the car last reported: when this app fetched the data, the last report from the car framed in amber, the vehicle and charging states, a warning that the gateway may be down or signed out or the car out of reach, and Refresh now](desktop-data-details.webp)

### Account

![The Account dialog: the initials of the signed-in account in a coloured circle beside its name, how it signed in and when the session ends, the avatar colours with automatic first and the user's own colour last, a button to manage API tokens and calendar feeds, then Sign out other devices in red beside Log out in orange](desktop-account.webp)

### What's new

![The What's new dialog: the installed version beside the newer one, a yellow frame with what to know before updating, then each release in between with what is new and fixed in it](desktop-whats-new.webp)

### The trip log on one favourite route

![The trip log narrowed to the favourite route Home to Utrecht over the year: a card with the route's usual time of 29 minutes above the totals, and only the route's runs in the list](desktop-trip-log-route.webp)

### Who drove

![The trip log with one trip picked that two drivers' phones went along on: a question mark beside it in the list, and in its details the drivers Sam and Robin as chips with the question "Two drivers' phones were on board. Who drove?" under them](desktop-trip-log-driver.webp)

### 12V battery

![The 12V battery dialog: where the battery rested each day of the last month, its lowest reading with the car parked, as a line well above a dashed warning line at 12.0 V; under it the lowest day, no days below the warning level, and the battery holding steady](desktop-battery-12v.webp)

### Temperature history

![The temperature history dialog: the temperatures inside and outside now and how far apart they are, both as lines over the last 48 hours, with the last 30 days further down](desktop-temperature-history.webp)

### Places visited

![The places visited dialog: every place the car went to as a circle on a map, wider for more visits, above a list with the most visited place first, when the car was last there and how long it usually stays](desktop-visited-places.webp)

### Charging now

![The dashboard while the car charges: in the overview, a ring around the car that fills in green as the battery nears its charge target, with the time left above the car and the charge power, AC and when it will be ready under it; under the car the level heading for its target](desktop-dashboard-charging.webp)

The same overview once the charge is done and the cable is still in: the ring is full, the cable and the ring turn blue, and a check takes the place of the time left.

![The dashboard with the charge done and the car still plugged in: in the overview, the ring full and blue with a check above the car, and the cable in blue](desktop-dashboard-charged.webp)

### Light theme

![The dashboard in the light theme](desktop-dashboard-light.webp)

## The menu's status

The bottom of the menu, beside every page on a desktop and in the menu on a phone: the car's connection, Refresh, and the info button that opens how fresh the data is. Each warns in its own way when something is off.

<!-- markdownlint-disable MD033 -->

| All well | Refreshing | Car offline | MG sign-in failed |
| -------- | ---------- | ----------- | ----------------- |
| <img src="status-online.webp" alt="The status row with the car online in green, Refresh, and the info button" width="160"> | <img src="status-refreshing.webp" alt="Refresh turning while the car is asked for fresh data" width="160"> | <img src="status-car-offline.webp" alt="The connection button saying Offline in red, as the car is out of reach" width="160"> | <img src="status-signed-out.webp" alt="The connection button saying MG signed out in red, as the gateway cannot sign in to the MG account" width="160"> |
| **No report for a day** | **No report for two days** | **Live updates paused** | **No connection to GarageStack** |
| <img src="status-data-aging.webp" alt="The info button turned into an amber warning, the car's last report over 24 hours old" width="160"> | <img src="status-data-stale.webp" alt="The info button turned into a red warning, the car's last report over 48 hours old" width="160"> | <img src="status-live-paused.webp" alt="A red Live updates paused line above the status row" width="160"> | <img src="status-no-server.webp" alt="The connection button saying No connection in amber, and no Refresh, while the server cannot be reached" width="160"> |
| **Places visited** | | | |
| <img src="mobile-visited-places.webp" alt="The places visited dialog on a phone: the map with a circle per place, and the list under it" width="180"> | | | |

<!-- markdownlint-enable MD033 -->

## Phone

<!-- markdownlint-disable MD033 -->

| Dashboard | Map | A single trip | Light theme |
| --------- | --- | ------------- | ----------- |
| <img src="mobile-dashboard.webp" alt="The dashboard on a phone" width="180"> | <img src="mobile-map.webp" alt="The map on a phone" width="180"> | <img src="mobile-map-trip.webp" alt="One trip against the speed limits on a phone" width="180"> | <img src="mobile-dashboard-light.webp" alt="The dashboard on a phone in the light theme" width="180"> |
| **Statistics** | **Trip log** | **Editing a route** | **Charge history** |
| <img src="mobile-statistics.webp" alt="The statistics on a phone" width="180"> | <img src="mobile-trip-log.webp" alt="The trip log on a phone" width="180"> | <img src="mobile-trip-edit.webp" alt="The route editor on a phone, the map above the controls" width="180"> | <img src="mobile-charge-history.webp" alt="The charge history on a phone: the period's totals above the list of charge sessions" width="180"> |
| **Planner** | **Settings** | **Logs** | **Changing the layout** |
| <img src="mobile-planner.webp" alt="The planner on a phone: the next seven days with the forecast, which scroll sideways, and Coming up under them" width="180"> | <img src="mobile-settings.webp" alt="The settings on a phone, the tabs as icons under the title" width="180"> | <img src="mobile-logs.webp" alt="The Worker's log entries on a phone" width="180"> | <img src="mobile-dashboard-edit.webp" alt="The dashboard in edit mode on a phone, opened with a long press on a card, with Reset and Done in a bar floating at the bottom" width="180"> |
| **Without a connection** | **High-voltage battery** | **Energy and efficiency** | **Settings for each car** |
| <img src="mobile-dashboard-offline.webp" alt="The dashboard on a phone with no connection, showing the car as this device last loaded it" width="180"> | <img src="mobile-hv-battery.webp" alt="The HV Battery dialog on a phone, with the charge current limit and the charge target" width="180"> | <img src="mobile-statistics-energy.webp" alt="The energy used per day and the efficiency on a phone" width="180"> | <img src="mobile-settings-vehicle.webp" alt="The Vehicle tab of the settings on a phone" width="180"> |
| **Bottom bar** | | | |
| <img src="mobile-bottom-nav.webp" alt="The dashboard on a phone with the bar along the bottom of the screen that can replace the menu button: Dashboard, Statistics, Map, Trip log and More, the page that is open marked by a line over its icon, the cards showing through its frosted glass" width="180"> | | | |
| **Signing in** | **The menu** | **Notifications** | **Connection** |
| <img src="mobile-login.webp" alt="The sign-in page on a phone" width="180"> | <img src="mobile-menu.webp" alt="The menu open on a phone: the pages, then the car, its connection, Refresh and the info button, Settings, and the account with its initials" width="180"> | <img src="mobile-notifications.webp" alt="The notifications dialog on a phone, its tabs beside the title" width="180"> | <img src="mobile-connection.webp" alt="The Connection dialog on a phone" width="180"> |
| **How fresh the data is** | **How long to keep climate on** | **Climate kept on longer** | **Account** |
| <img src="mobile-data-details.webp" alt="The Data dialog on a phone, warning that the car has not reported for over 24 hours" width="180"> | <img src="mobile-climate-run-length.webp" alt="The climate dialog on a phone with climate being switched on, and chips for 10 to 40 minutes" width="180"> | <img src="mobile-climate-run.webp" alt="The climate dialog on a phone during a run, kept on until the run ends with a +10 min button" width="180"> | <img src="mobile-account.webp" alt="The Account dialog on a phone" width="180"> |
| **12V battery** | **One favourite route** | **Walk-away locking** | **Charging now** |
| <img src="mobile-battery-12v.webp" alt="The 12V battery dialog on a phone" width="180"> | <img src="mobile-trip-log-route.webp" alt="The trip log on a phone, narrowed to one favourite route, its usual time above the totals" width="180"> | <img src="mobile-settings-auto-lock.webp" alt="Lock when left unlocked in the settings on a phone, with when to lock" width="180"> | <img src="mobile-dashboard-charging.webp" alt="The dashboard on a phone while the car charges: the charge ring around the car with the time left above it, and the target under the car" width="180"> |
| **Charge complete** | **Before you leave** | **Year in review** | **Following a live drive** |
| <img src="mobile-dashboard-charged.webp" alt="The dashboard on a phone with the charge done and the car still plugged in: the overview's ring full and blue with a check" width="180"> | <img src="mobile-climate-schedule-departure.webp" alt="A climate schedule on a phone that starts 15 minutes before the car usually leaves home, with the usual times under it" width="180"> | <img src="mobile-year-review.webp" alt="The year in review on a phone: the totals and highlights as cards" width="180"> | <img src="mobile-live-trip.webp" alt="A live drive link opened on a phone: the car on the map, its speed and when it last reported" width="180"> |
| **Live drive link** | **Doors, boot and a window open** | **What's new** | **Temperature history** |
| <img src="mobile-live-trip-link.webp" alt="The Live drive link dialog on a phone, with the address just made to copy" width="180"> | <img src="mobile-dashboard-open.webp" alt="The dashboard on a phone with the driver's door, a rear door and the tailgate drawn open, and the passenger's window lit up amber" width="180"> | <img src="mobile-whats-new.webp" alt="The What's new dialog on a phone" width="180"> | <img src="mobile-temperature-history.webp" alt="The temperature history dialog on a phone: the temperatures now, and the last 48 hours inside and outside" width="180"> |
| <img src="mobile-dashboard-new-year.webp" alt="The dashboard in the New Year theme on a phone, with fireworks bursting over the overview" width="180"> | <img src="mobile-settings-data.webp" alt="The Data & API tab on a phone, with the webhooks under the API tokens" width="180"> | | |

<!-- markdownlint-enable MD033 -->

## Taking new ones

`pnpm screenshots` in `frontend/` takes every screenshot here from a running demo, and copies the dashboard, map and statistics ones to the install screenshots in the app's manifest (`frontend/public/screenshot-*.webp`). The website's [screenshots page](https://joszz.github.io/GarageStack/screenshots.html) shows the same files, with the finer points (the dialogs behind the menu's status and the close-ups of its states) folded behind a "More detail" line, and follows with its next deploy.

### When

- **Before a release whose changes show**: a page, a dialog or the menu that looks different, or a new one. Retake the gallery in a pull request of its own and merge it before tagging (see [RELEASING.md](../RELEASING.md#before-tagging)), so the README, the website and the install screenshots show what the release ships.
- **With a pull request that adds a page, a dialog or a state worth showing**: add a shot for it in that pull request (see [Adding a shot](#adding-a-shot)).

`pnpm screenshots:check` (part of `pnpm check` and CI) fails while a shot's file is missing, a file belongs to no shot, this README or the website's screenshots page leaves one out, or an install screenshot differs from the gallery's it is copied from.

### How

Against the demo Docker stack, the same one CI's browser tests use:

```bash
cp .env.demo.example .env.demo
docker compose --env-file .env.demo -f docker-compose.demo.yml up -d --build   # repository root
cd frontend
pnpm screenshots                                                 # all, from http://localhost:8080
pnpm screenshots http://localhost:8080 menu status-signed-out    # only these
pnpm screenshots --list                                          # every shot's files
pnpm screenshots:check                                           # is everything in place?
```

Or against a local demo API and the Vite dev server, which picks up a frontend change without a build:

```bash
dotnet run --project src/GarageStack.Api --launch-profile Demo   # repository root, port 5000
cd frontend && VITE_DEMO_MODE=false pnpm dev                     # port 5173, in a second terminal
pnpm screenshots http://localhost:5173
```

`VITE_DEMO_MODE=false` keeps the demo banner and Demo Controls out of the pictures; the API stays in demo mode. A full run takes about 15 minutes, half a minute a shot, and prints each file as it writes it. Look through the changed pictures in the pull request before merging: GitHub shows the old and the new side by side.

What every shot has in common:

- It signs in as `demo` (`DEMO_USERNAME` and `DEMO_PASSWORD` for another account) with Remember me on, and saves the theme, English, the last 30 days on the map and the statistics, and the speed-limit colours on a selected trip to that account.
- Desktop shots are 1280 x 800, phone shots 390 x 844 at twice the pixel density, and the close-ups of the menu's status 220 x 340 at twice the density. The driving dashboard is an animated WebP: the script drives the demo car on a step at a time (`drivenOnKm` in the demo's status override), holds the page's CSS animations at each frame's moment, and lays the frames out itself (`scripts/screenshots/animatedWebp.mjs`), so it needs no image library either. All are in the dark theme apart from the light-theme dashboards, in English with the region of the Netherlands (the browser's time zone is Europe/Amsterdam).
- The states come from the demo's own controls where it has them (the car offline, the gateway signed out) and from the browser for the rest: taken offline for no connection, the live updates hub refused, and the browser's clock moved a day or two ahead for data that has aged.
- The maps need the internet for their tiles; behind a proxy, `HTTPS_PROXY` is used for them. `CHROMIUM_PATH` points at a Chromium other than Playwright's own. Keep the manifest's `sizes` in `frontend/vite.config.ts` in step if the sizes change.

### Adding a shot

1. Add it to `SHOTS` in [`frontend/scripts/screenshots/shots.mjs`](../../frontend/scripts/screenshots/shots.mjs): its file name, the page it starts on, and a `prepare` step that opens what it shows. The comments there describe every option: the devices it is taken on, the theme, a clock moved ahead, live updates refused, a close-up of the menu, and an `after` step that undoes what `prepare` saved on the demo server.
2. Take it: `pnpm screenshots http://localhost:8080 <file>`.
3. Show it here and on the website's `site/screenshots.html`, with alt text that says what the picture shows. The website leads with the main pages: a shot marked `detail` (a dialog behind a button, a close-up of one state) goes in the folded "More detail" section at the bottom of that page, the others in its galleries above. This README shows every shot.
4. `pnpm screenshots:check` passes once all three agree.

The steps find controls by their accessible names and by the classes the app's own tests use, so a change of layout rarely breaks them. A control that has gone fails the run within 30 seconds, naming it.

### When a run goes wrong

- **The sign-in page is stuck on "Loading..."**: the API's rate limit. The demo stack allows 2,000 requests a minute; a local API wants `RateLimits__GlobalPerMinute=5000` in front of `dotnet run`. Sign-ins are limited to 10 in 5 minutes, and a full run signs in five times (once per device and theme), so wait a few minutes before a third run in a row.
- **A map stays blank**: its tiles did not arrive in time. Take that shot again on its own.
- **The single trip shows the trip in progress**: the demo's trips changed and the drive from Amsterdam to The Hague is no longer in the list. Pick another in `selectTrip`.
- **A shot failed half way**: its `after` step still runs, so the demo car comes back online and the gateway signs in again. Restarting the demo resets everything else.
