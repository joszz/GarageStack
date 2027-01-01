# Troubleshooting

When the data stops, a trip or a charge is missing, or GarageStack will not start. Each section starts from what you see.

New data travels a chain: the car, the MG servers, the gateway (signed in to your MG account), GarageStack's MQTT broker, the Worker, the database, and the page. When something stops, it is one of those links. The menu's connection button (the Wi-Fi icon at the bottom of the menu) shows the car's state, the MG sign-in and the live updates. The info button beside it shows when the car last reported.

## Nothing has arrived since installing

On a new install the dashboard says it is waiting for the car.

- **Give it a few minutes.** After the first start the gateway signs in to the MG account and asks the car for its status. A car that is asleep reports when it next wakes up, which can be the next drive or charge.
- **Check the MG sign-in.** If the connection button says **MG signed out**, see [MG sign-in failed](#mg-sign-in-failed).
- **Check the logs.** **Logs** in the menu shows the API's and the Worker's log. A Worker that cannot reach the MQTT broker, or a broker that refuses the Worker's password, says so there.
- **Check the car is the owner's.** GarageStack needs the vehicle owner's MG account. A shared or secondary account fails with error 1100003 (see [MG iSmart account and session limits](INSTALLATION.md#mg-ismart-account-and-session-limits)).

## MG sign-in failed

The connection button says **MG signed out**, and a notification of the same name may have arrived. No new data comes from the car until the gateway can sign in again. It tries every 15 minutes by itself.

The usual causes:

- **Someone signed in elsewhere with the same account.** The MG servers allow one session per account. Signing in to the official MG app, or adding an MG integration to Home Assistant, with the account GarageStack uses ends GarageStack's session. Keep the owner account for GarageStack and give the MG app a secondary account; see [MG iSmart account and session limits](INSTALLATION.md#mg-ismart-account-and-session-limits). For Home Assistant, connect it to GarageStack's broker instead ([HOME_ASSISTANT.md](HOME_ASSISTANT.md)).
- **The password changed.** Put the new one in `SAIC_PASSWORD` and restart the container.
- **The MG servers are down.** Then the official app fails too. Nothing to do but wait.

## The data is old

The menu's info button turns amber after a day without a report from the car and red after two, and opens when the car last reported. After `STALE_DATA_HOURS` (48 by default) a **No data from the car** notification goes out.

Old data is normal for a car parked for a while: the gateway asks a car that has gone to sleep for news about once a day. **Refresh** in the menu asks the car now.

If Refresh brings nothing:

1. **Check the MG sign-in** (above).
2. **Check the car is reachable.** The connection button shows **Offline** when the MG servers cannot reach the car: in an underground car park, abroad without coverage, or with a flat 12 V battery.
3. **Check the server.** `/api/health` answers 200 when the database, the MQTT broker and the Worker are all well, and 503 with the one that is not. A monitoring tool can watch it.

## A trip is partly or wholly a straight line

The route is drawn between the positions the car reported, so a straight line means none came in on that stretch.

The usual cause is **someone signed in elsewhere with the same MG account**: the MG app on a phone, or another MG integration. That signs the gateway out. It waits 15 minutes before it signs in again, so that it does not keep throwing the other one out, and a drive can be over by then. If the app is still in use it is signed out again straight away, and the route gets one position every quarter of an hour.

- **Check that this is it.** The gateway's log says `API Client got logged out, logging back in 900 seconds` each time. With Docker Compose: `docker logs saic-mqtt 2>&1 | grep "logged out"`. In the all-in-one container it is in `/data/logs/saic-gateway.log`.
- **Keep the owner account for GarageStack alone**, and sign in to the MG app with a secondary account, on every phone that has it; see [MG iSmart account and session limits](INSTALLATION.md#mg-ismart-account-and-session-limits).
- **Cannot do without the app on the same account?** A lower `SAIC_RELOGIN_DELAY` (in seconds, 900 by default) makes the gaps shorter, but signs the app out sooner. See [how to set it](CONFIGURATION.md#how-often-the-gateway-asks-the-car).

A car without mobile coverage, or an outage at MG, leaves the same kind of gap, without that line in the log.

## A trip is missing

- **A trip shows only once the car has been parked for a while.** The one being driven, and one that ended in the last few minutes, are not in the trip log yet.
- **A drive no poll caught.** A car the gateway takes to be asleep is polled about once a day, so a short drive can pass without a single position. When the car is next seen somewhere else and the odometer went up by about that far, GarageStack still saves the trip, as a straight line between the two places, with the odometer's distance.
- **A longer silence.** When nothing at all arrived for more than two days (the gateway or the server was down), drives in that stretch cannot be told apart, and none is made up.
- **A hidden trip.** Switch on **Show hidden trips** under **Filters** in the trip log.

A route that is wrong can be fixed with **Edit route**; see the [trip log](features/TRIP_LOG.md#edit-the-route).

## A charge is missing

- **A charge on a timer while the car slept** sends nothing while it runs. GarageStack rebuilds it from the start and end times the car reports when it wakes, with the battery level from just before and after it. Its power is not known.
- **A charge with no reading close to it on either side** cannot be placed, and is left out rather than guessed.
- **Climate on the plug** looks like charging to the car, but leaves the battery no fuller, so it is left out.

## The kWh figures are too high or too low

The energy used, the consumption and the kWh charged are off by the same part, while the percentages and distances are right: GarageStack counts on another battery size than your car has. [Check your battery size](INSTALLATION.md#check-your-battery-size).

## Asking for help

Open an issue with the **Bug report** form on GitHub, and attach the diagnostics file: **Settings > Data & API > Diagnostics**. It holds the version, which parts are on and healthy, per car its model and type, the last 7 days of readings, and the warnings and errors of the last 7 days from the logs. VINs, licence plates, positions, email and IP addresses and web addresses are taken out; of a position it says only whether a reading came with one. Look it over before you share it.

Download it soon after the problem: it covers the last 7 days only.

## The container will not start

### 28P01: password authentication failed for user "garagestack"

The all-in-one container's API keeps restarting with this error when the data directory holds a database that a previous container version left half set up. See [the all-in-one README](../docker/all-in-one/README.md#28p01-password-authentication-failed-for-user-garagestack) for how to start it afresh.

### The page answers 502 right after starting

The database or the API is still starting. On a first start, which also sets up the database, allow up to a minute. `/api/health` answers once the API is up.

### I cannot sign in to GarageStack

Unless you set `AUTH_USERNAME` and `AUTH_PASSWORD`, or single sign-on, the login is the MG account's: `SAIC_USER` and `SAIC_PASSWORD`. Setting `OIDC_AUTHORITY` replaces the password login with **Sign in with ...**; see [AUTHENTICATION.md](AUTHENTICATION.md). After ten tries within five minutes from one address, the login asks you to wait before the next.
