# Notifications

GarageStack tells you when something about the car needs attention: in the app's bell, and as a push notification on your phone or computer once you [set that up](#setting-up-push). A [webhook](../WEBHOOKS.md) sends them to Home Assistant or another program as well.

- [Setting up push](#setting-up-push)
- [Choosing what you get](#choosing-what-you-get)
- [Buttons on a notification](#buttons-on-a-notification)
- [Every notification](#every-notification)
- [Language](#language)

**When they come.** The car's state is checked every 5 minutes. Engine started, MG app messages and a failed MG sign-in go out as they happen.

**No repeats.** An alert is sent at most once an hour per car, and once per report from the car: a car that sleeps for days with a soft tyre is reported once, not every hour.

## Setting up push

On each device, switch push on under **Settings > Notifications**. Until then, notifications still appear in the app's bell. Push needs [HTTPS](../HTTPS.md).

GarageStack signs its pushes with a pair of keys (VAPID). It makes them on its first start and keeps them in the database, so a [backup](../UPDATING_AND_BACKUP.md) of the database holds the private key as well.

To use a pair of your own, set both `VAPID_PUBLIC_KEY` and `VAPID_PRIVATE_KEY`, in `.env` or on the container, and restart GarageStack. They go before the pair in the database. Make them with Node.js or with Docker:

```bash
npx web-push generate-vapid-keys
```

```bash
docker run --rm node:lts-alpine npx --yes web-push generate-vapid-keys
```

Keep the pair you use: with other keys, everyone has to switch push on again.

A browser that allowed notifications but has push switched off still shows them while GarageStack is open.

## Choosing what you get

**Settings > Notifications** has a list of every type your car can produce. It is kept per device: a type you switch off on your phone still reaches your laptop, and still shows in the bell.

The **weekly and monthly summary** work the other way round. A device gets them only once you switch them on there, and **Select all** and **Deselect all** leave them alone.

Some types need something switched on for the whole installation first:

| Types | Need |
| --- | --- |
| Rain, frost, winter and summer tyres | `WEATHER_ENABLED=true` |
| APK, recalls, insurance | `RDW_ENABLED=true` and a [plate](PLANNER.md#dutch-registration-rdw) |
| Arriving, leaving, plugging in | Switched on for a [saved place](TRIP_LOG.md#places) |
| A favourite route finished | Switched on for a [favourite route](TRIP_LOG.md#favourite-routes) |
| Driven without a known phone | [Drivers](TRIP_LOG.md#who-drove) with their phones |

### With more than one car

- **In the settings**, the **Car** picker chooses whether the list is for all cars or for one. A type switched off for all cars stays off for each of them. One switched off for a single car stays on for the others.
- **In the bell**, a filter shows all cars or one. **Archive all** and **Delete all** then act on what is shown. The unread count always counts every car.
- A notification about no car in particular, such as a failed MG sign-in, follows the list for all cars.

## Buttons on a notification

On Android, and in Chrome and Edge on a computer. Safari on iOS shows no buttons: there, tapping the notification opens the app.

| Notification | Button | What it does |
| --- | --- | --- |
| Car left unlocked | **Lock** | Locks the car |
| Climate starts soon | **Skip this time** | Leaves out that run of the climate schedule |
| Climate is on, from a schedule | **Switch off** | Switches climate off again |
| Climate stops soon | **+10 min** | Keeps climate on ten minutes more |
| Frost before you leave | **Defrost first** | Books a front defrost 15 minutes before you usually leave |
| Time for winter or summer tyres | **Fitted** | Sets the tyres on the car and logs the swap |
| Maintenance due soon or overdue | **Mark as done** | Logs the service today, at the car's current odometer |

The notification then says the command was sent or the service logged. When it could not be done, the app opens instead. `CORS_ORIGIN` must match the address you use, as for every command.

## Every notification

A notification goes out when it happens, day or night. The ones that can wait come from 08:00 in the server's time zone (`TZ`): a slow puncture, winter and summer tyres, maintenance and registration, and the summaries.

The levels in `CODE` are [settings](../CONFIGURATION.md#the-car). Most can also be set per car under **Settings > Vehicle**.

### Locks, doors and the car itself

| Notification | When |
| --- | --- |
| Car left unlocked | Unlocked with the engine off. With [walk-away locking](REMOTE_CONTROL.md#walk-away-locking) on and everything closed, only when that lock did not go through |
| Locked when left unlocked | Walk-away locking locked the car, and the car confirmed it |
| Door left open | A door, the boot or the bonnet is open with the engine off |
| Window left open | A window is open with the engine off |
| Engine started | The engine goes from off to running |
| Moved while parked | The car is more than 1.5 km from where it parked, with the engine off: towed, or taken on a ferry. Once per parking, with the car's first report after the move |
| Driven without a known phone | Every driver has a phone that was more than a kilometre from the car during the trip. For trips that ended in the last six hours |
| MG app message | The official MG app gets a message, such as an alarm. See [below](#messages-from-the-mg-app) |

GarageStack cannot tell you that the keys are still in the car: the car does not report that.

### Tyres, battery and fuel

| Notification | When |
| --- | --- |
| Low tyre pressure | A tyre is below `TYRE_PRESSURE_LOW_BAR` (2.2 bar) |
| High tyre pressure | A tyre is above `TYRE_PRESSURE_HIGH_BAR` (3.2 bar) |
| Possible slow puncture | Over two weeks, one tyre lost `TYRE_PRESSURE_DROP_BAR` (0.15 bar) or more that the other three kept. The weather moves all four together, so it does not count. At most once every three days |
| Low EV battery | The charge is below `LOW_EV_PERCENT` (20 %), on a plug-in car |
| Low fuel | The tank is below `LOW_FUEL_PERCENT` (15 %), on a hybrid or plug-in hybrid |
| Low 12V battery | Below `AUX_BATTERY_LOW_VOLT` (12.0 V) several times in a row with the engine off. Once per parking, and again after another 0.3 V |

### Charging

| Notification | When |
| --- | --- |
| Charging complete | Charging stops while the cable is still connected. When the MG cloud stops sending charge data halfway, it waits until the car confirms the charge has ended |
| Charging interrupted | Charging stops because of a fault the car names, such as the charger, an overheating port or a plug not fully in. Unplugging during a charge sends nothing |
| Not plugged in at a place | The car is left at a place with **Remind me to plug in** on, below the level set there and not connected. Once per parking, about 10 minutes after parking |
| Charge before you leave | You usually leave in 10 to 14 hours, the charger is not connected, and the charge is below what you usually use that weekday plus 10 points. Not sent when **Not plugged in at a place** already was |

**Charge before you leave** learns the usual use from the last eight weeks: the level three days in four stay under. It needs at least three days of driving on that weekday.

### Weather

| Notification | When |
| --- | --- |
| Rain on an open window | Rain is forecast within the hour (at least 0.3 mm, with a 50 % chance) where the car is parked with a window open. Once per parking |
| Frost before you leave | You usually leave in 10 to 14 hours, it gets down to 2 °C or below before that, and no climate schedule runs in the two hours before it. Once per departure |
| Time for winter or summer tyres | Every day of the coming week averages below 7 °C on summer tyres, or above it on winter tyres. For summer tyres only in spring and summer. At most once per season |

Say which tyres are on the car under **Settings > Vehicle > Tyres on the car**. All-season tyres get no reminders. "Usually leave" is worked out as for [climate schedules](PLANNER.md#when-it-starts).

### Places and routes

Each of these is switched on per [place](TRIP_LOG.md#places) or [favourite route](TRIP_LOG.md#favourite-routes).

| Notification | When |
| --- | --- |
| Arrived at a saved place | The car parks there. Not for a drive that never left it |
| Left a saved place | The car's first position outside the place. Only starting the engine sends nothing |
| A favourite route finished | A run of the route ended, with how long it took against the usual |

### Climate

| Notification | When |
| --- | --- |
| Scheduled climate about to start | A schedule runs in 15 minutes, so you can still [skip it](PLANNER.md#skipping-one-run). Nothing for a run that would not go ahead |
| Scheduled climate | A schedule ran: climate started, the car refused, or it did not answer. Nothing for a run skipped because the car was in use or the day was mild |
| Climate kept on longer | Climate stops in about 2 minutes, or the car did not let itself be started again |

### Maintenance and registration

| Notification | When |
| --- | --- |
| Maintenance due | An item reaches 90 % of its interval, or passes it. Checked every 6 hours, at most once a week per item |
| Your own reminders | A week before a [reminder's](PLANNER.md#reminders) date and on it, from 08:00. Then once a week until it is done |
| APK due | The APK runs out within 30 days, and again within 7 |
| APK expired | The last valid day has passed. Repeated monthly |
| Open recall | The RDW lists a recall that has not been repaired. Once per recall |
| No insurance on record | The RDW has no WAM insurance for the car. Repeated monthly |

### The connection to the car

| Notification | When |
| --- | --- |
| No data from the car | Nothing arrived for `STALE_DATA_HOURS` (48 hours) |
| MG sign-in failed | GarageStack could not sign in to the MG account. Once per outage |

[Troubleshooting](../TROUBLESHOOTING.md) says what to do about both.

### Summaries

| Summary | When |
| --- | --- |
| Weekly summary | Monday from 08:00, about the week before |
| Monthly summary | The 1st from 08:00, about the month before |

They are made once a device has switched them on, or a [webhook](../WEBHOOKS.md) takes them.

They have the trips and the distance, with the fuel used on a plain hybrid and the energy used on a full electric car. A plug-in hybrid's has no energy, as MG counts that on a battery of another size. Where [a day's use is not known](DASHBOARD.md#what-the-car-does-not-count), the total is left out and the consumption is over the other days. A period without driving sends nothing. Days follow the server's time zone (`TZ`).

### Messages from the MG app

These are passed on as MG wrote them, in the language of your MG account, each one once. Left out are "vehicle started", which **Engine started** covers, and messages more than a day old. One that arrives while GarageStack's Worker is not running is not sent afterwards.

## Language

Notifications are written on the server, so their language is a setting of the installation: `NOTIFICATION_LANGUAGE` is `en` (default), `nl`, `es`, `fr`, `pt` (Brazilian Portuguese) or `pt-PT` (European Portuguese). The language of the app does not change it. They use a 24-hour clock.
