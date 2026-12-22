# Architecture

This is an overview of how GarageStack's services fit together, for contributors who need
the map before their first PR. For end-user setup, see [README.md](../README.md); for local dev
without a real car, see [DEMO.md](DEMO.md).

## Services

```text
                     ┌──────────────────────┐
                     │   SAIC / MG cloud     │
                     └──────────┬────────────┘
                                │ polls
                     ┌──────────▼────────────┐
                     │  saic-mqtt-gateway     │  (third-party image, pinned version)
                     └──────────┬────────────┘
                                │ publishes telemetry / subscribes to commands
                     ┌──────────▼────────────┐
                     │      Mosquitto         │  MQTT broker
                     └────┬─────────────┬─────┘
                          │             │
              subscribes  │             │  publishes commands
                     ┌────▼───┐     ┌───▼────┐
                     │ Worker │     │  Api   │◄──── frontend (Vue SPA, via nginx)
                     └────┬───┘     └───┬────┘
                          │  writes     │  reads/writes,
                          │             │  LISTENs for pg_notify
                     ┌────▼─────────────▼────┐
                     │      PostgreSQL         │
                     └─────────────────────────┘
```

- **saic-mqtt-gateway** (`saicismartapi/saic-python-mqtt-gateway`, pinned in `docker-compose.yml`) polls the SAIC/MG cloud API on GarageStack's behalf and publishes telemetry to MQTT, and relays commands published back to MQTT to the cloud API. This is the only piece of the stack that isn't part of this repo.
- **Mosquitto** is the MQTT broker all telemetry and commands flow through. Requires auth; not exposed to the LAN by default. Its password and ACL files are generated on every start by [docker/mosquitto-auth.sh](../docker/mosquitto-auth.sh), shared by Compose and the all-in-one image. An optional, restricted second login lets Home Assistant consume the gateway's MQTT discovery directly (see [HOME_ASSISTANT.md](HOME_ASSISTANT.md)).
- **Worker** (`GarageStack.Worker`) subscribes to MQTT and writes telemetry to Postgres. Runs on its own, no inbound HTTP.
- **Api** (`GarageStack.Api`) serves the REST API and SignalR hub the frontend talks to, and separately publishes outbound MQTT messages: remote commands (lock, climate, etc.), and, every five minutes, Home Assistant discovery for what only GarageStack knows (`HomeAssistantPublisher`: the APK and recalls, the maintenance due first, the last trip, from `VehicleFactsService`, which the Homepage widget reads too).
- **Postgres** is the only datastore. The Api also uses it as a pub/sub channel (`pg_notify`/`LISTEN`) to learn about writes the Worker makes, so it can push live updates without polling the DB.
- **frontend** is a Vue 3 SPA built and served by nginx; the only service with a public port by default.

## Data flow: a telemetry update reaching the browser

1. `saic-mqtt-gateway` polls the SAIC cloud and publishes one MQTT message per changed field to a topic like `saic/{user}/vehicles/{vin}/drivetrain/soc`.
2. `MqttConsumerService` ([src/GarageStack.Worker/Mqtt/MqttConsumerService.cs](../src/GarageStack.Worker/Mqtt/MqttConsumerService.cs)) is subscribed to `saic/#`. It keeps the connection alive and offers every message to a chain of handlers, the first one to claim it winning: Home Assistant discovery, the car's capability configuration, MG app messages, command results, and telemetry last. `TelemetryHandler` ([src/GarageStack.Worker/Mqtt/TelemetryHandler.cs](../src/GarageStack.Worker/Mqtt/TelemetryHandler.cs)) maps the payload onto a `TelemetrySnapshot` field via `TelemetryMapper` and writes it to Postgres. A single poll cycle produces several MQTT messages in quick succession, so messages arriving within a 15s window are merged into one row instead of one row per field (see the comments on `MergeOrAddTelemetryAsync` in that file for why this needs a per-vehicle lock). The handlers share a `VehicleResolver`, which caches the vehicle id per VIN. Messages reach the handlers through a queue, stamped with the time they arrived and handled one at a time in that order. While Postgres is not taking connections (a restart, an update of its container), the message at the front is tried again with a growing wait, up to 30 s, and the rest wait behind it. The readings of that stretch are stored late, but at their own times. The queue holds 50,000 messages; a longer outage drops the oldest.
3. Each write calls `pg_notify('telemetry_updated', vehicleId)`.
4. `TelemetryNotificationService` ([src/GarageStack.Api/Services/TelemetryNotificationService.cs](../src/GarageStack.Api/Services/TelemetryNotificationService.cs)), a background service in the Api process, holds a `LISTEN telemetry_updated` connection. On notification it debounces briefly (to coalesce a poll cycle's several writes into one update), re-reads the merged latest snapshot, and broadcasts it over SignalR to browsers subscribed to that vehicle's group.
5. The frontend's `useSignalR` composable ([frontend/src/composables/useSignalR.ts](../frontend/src/composables/useSignalR.ts)) receives the `telemetryUpdated` event and updates the UI. There is no polling fallback - if the SignalR connection drops, the dashboard goes stale until it reconnects.

The same `pg_notify`/`LISTEN`/SignalR pattern also carries `notification_created` (push/in-app alerts), `trip_completed` and `command_result` (see below) events. The channel names live in `PgChannels` and every publisher goes through the `NotifyAsync` extension in [src/GarageStack.Data/Extensions/PgNotifyExtensions.cs](../src/GarageStack.Data/Extensions/PgNotifyExtensions.cs), which is a no-op on the in-memory provider used by demo mode and the tests. The `notification_created` payload is the `NotificationCreatedPayload` record in Core, serialized by the Worker and deserialized by the Api, so the two processes cannot disagree about its shape.

Push notification texts are written by the Worker, which has no browser request to take a language from; they come from `Resources/NotificationStrings*.resx` in the Worker project and the language is the `NOTIFICATION_LANGUAGE` deployment setting. The marker types for these resources (`NotificationStrings`, and `WidgetStrings` in the Api) must stay in their assembly's root namespace: the resource localizer maps a marker in a sub-namespace to a resource path that does not exist and silently falls back to the keys.

Some notifications carry buttons. `NotificationActions` in Core names them by category (`lock` on `unlocked-parked`, `maintenance-done` on the maintenance reminders), and `PushPayload` in the Worker puts them in the push message with their translated labels, the text to show once done, the car's VIN and, for a reminder, the maintenance item. The service worker (`frontend/src/sw.ts`) knows each by name and carries it out through the same endpoints the app uses (`POST .../commands/lock`; `GET .../status` for the odometer, then `POST .../maintenance/{id}/log`), with the session cookie, since it is the same origin. It shows the notification again with the done text, or opens the app when the request fails. The buttons exist only in the push; the in-app panel has none.

Messages from the official MG app are the one notification the Worker does not write itself: `VehicleMessageHandler` ([src/GarageStack.Worker/Mqtt/VehicleMessageHandler.cs](../src/GarageStack.Worker/Mqtt/VehicleMessageHandler.cs)) passes on SAIC's own text from the gateway's `events/vehicleMessage` event. The gateway publishes its latest message again every time it starts, so the handler remembers the newest message id per vehicle (`Vehicle.LastMessageId`) and pushes each message once; its summary explains how it pairs the event with that id.

`TelemetryHandler` is also the one place that watches the engine. A start sends the engine-start notification at once (with a one-hour cooldown). A stop ends the trip: it raises `trip_completed` and writes `Vehicle.LastParkedAt`, which the five-minute notification check reads to give a driver ten minutes to unload before it warns about an open door or window.

## Sending a command to the car (the reverse path)

The frontend calls `POST /api/vehicles/{vin}/commands/{command}` on the Api, which publishes an MQTT message via `MqttPublisher` ([src/GarageStack.Api/Services/MqttPublisher.cs](../src/GarageStack.Api/Services/MqttPublisher.cs)) - a separate MQTT client from the Worker's, since the Api only ever publishes and the Worker only ever consumes. `saic-mqtt-gateway` picks the message up and relays it to the SAIC cloud API. `VehicleCommandGate` ([src/GarageStack.Api/VehicleCommandGate.cs](../src/GarageStack.Api/VehicleCommandGate.cs)) serializes commands per VIN server-side, since the real gateway only processes one command at a time. The command names and their gateway topics live in `VehicleCommands` ([src/GarageStack.Core/Helpers/VehicleCommands.cs](../src/GarageStack.Core/Helpers/VehicleCommands.cs)), one table for both directions, and `VehicleCommandSender` is the one place a command is checked and published.

The gateway answers every command on the same topic with `/set` swapped for `/result`: `Success`, or `Failed: <reason>` once the SAIC API gives up (it polls for up to 30 seconds). The Worker parses that (`GatewayCommandResult`) and raises `command_result`. The Api releases the command gate for that VIN and pushes a `commandResult` event over SignalR, named by the command the browser sent. `useVehicleCommand` then settles the matching pending command: a refusal clears it and shows the reason. A success clears a command that no telemetry reports (the horn, the charge current limit). A command that telemetry does report stays pending until the telemetry shows it, but a batch can already move on to its next command. Without an answer, the 45-second hold on both sides still applies, which is also what happens in demo mode.

Two details matter here. Gateways up to 0.12.0 published results retained, and the broker still holds those, so it replays the last one per command on every subscribe; the Worker drops retained results, or a restart would show an old failure as new. And an answer names a command but not a request, so a browser only takes an answer for a command it is still waiting on.

### Climate schedules

The gateway has charging and battery-heating schedules of its own, but none for climate, so GarageStack runs climate schedules itself. The Api keeps them (`ClimateScheduleEndpoints`) and works out each one's next run on every save (`ClimateScheduleCalendar`): a schedule is a time on the clock in the IANA time zone the browser had when it was made, so 07:30 stays 07:30 across daylight saving time. A time skipped when the clocks go forward runs just after the jump, and a time that happens twice when they go back runs the first time only.

The Worker runs them. `ClimateScheduleService` looks every 15 seconds for schedules that are due and claims each one before it runs (a repeating schedule moves on to its next run, a one-off switches itself off), so a restart in the middle never runs a schedule twice. A run found more than 10 minutes late is recorded as missed instead: a car warmed long after its driver left is no use. `ClimateScheduleRunner` skips a run while the engine runs, or when the schedule only wants cold or hot days and the outside temperature says otherwise: a reading of the car's from the last three hours, or else, with `WEATHER_ENABLED`, the forecast for that hour where the car is parked (see [Weather forecast](#weather-forecast)). With neither, it runs. Otherwise it sends the commands one at a time (temperature first, since the gateway only stores it while climate is off, then the climate mode, then the extras), sends a command again after 30 seconds, up to three times, when the car refused it only because it was still busy with another (SAIC return code 8, as a car woken from a long sleep can answer), stops at the first one refused or unanswered otherwise, records the outcome on the schedule, and sends one push in the `climate-schedule` category. Once the car switched climate on, the runner starts a climate run (below) of the schedule's `DurationMinutes`, counted from that answer, even when an extra after it failed.

Only the Api publishes commands, through the same `VehicleCommandSender` and gate as the browser. So the Worker asks for each command on the `vehicle_command_requested` channel, the one pg channel that is a request rather than news, and waits for the gateway's answer itself (`CommandAnswerWaiter`, completed by `CommandResultHandler`). The Api handles each request apart from its LISTEN loop, because a request may wait up to 90 seconds for the gate, and the `command_result` that frees the gate must not queue up behind it. A request the Api never sees (it is down, or reconnecting to Postgres) ends as no answer after 150 seconds rather than as a late start. Because answers carry no request id, a command sent by hand at the same moment as a scheduled run can count as that run's answer; the command still reaches the car, only the recorded outcome can be off.

The Api (edits) and the Worker (claims and outcomes) both write a schedule, so `ClimateSchedule.Version` is a concurrency token: an edit is applied again on top of a claim it raced with, and a claim on a schedule edited since it was read is left for the next look.

### Climate runs

The car switches remote climate off after 10 minutes, and the SAIC API takes no duration: the climate command sends only the fan speed, the temperature and A/C on or off. So climate kept on longer is climate started again. A `ClimateRun` (one row per car, the last one kept after it ends so the page can say why) holds the mode, when the run ends (`Until`), when the current cycle started and how many restarts there were.

A climate schedule starts one too (see above). The climate card starts a run (`PUT /api/vehicles/{vin}/climate-run`) once its climate command went through, of the length chosen there; the card starts on `CLIMATE_RUN_MINUTES` or the car's own `VehicleSettings.ClimateRunMinutes`. `POST .../extend` adds ten minutes, never past 40 from now, and also takes up a run that finished less than one cycle ago. Switching climate off through the command endpoint ends the run.

`ClimateRunService` in the Worker looks at every run going on every 15 seconds and asks `ClimateRunPlanner` (Core) what to do. A cycle is started again 15 seconds after its 10 minutes ran out, so the car has switched climate off and does not take the start for one already running, and only while at least a minute of the run is left. The run ends at `Until`, when the car reports a speed during the run (it is being driven), or when it reports climate off more than a minute after a cycle started and more than a minute before it would run out (switched off in the MG app or Home Assistant). A restart goes through `IVehicleCommandClient` like a schedule's commands, sent again when the car is busy (`BusyCarRetry`); one the car refuses or does not answer ends the run and sends a push in the `climate-run-failed` category. About two minutes before climate stops for good (no restart left before `Until`), the planner says to tell the user: the Worker marks the run (`EndingNotifiedAt`, so it is said once) and sends a push in the `climate-run-ending` category whose **+10 min** button (`climate-extend`) the service worker carries out with `POST .../extend`. The push asks the push service to keep it only until climate stops, since it is no use after. An extension clears the mark, and the new end is announced in its turn. Each change raises `climate_run_changed`, which the Api passes on as a `climateRunChanged` SignalR event, and the page reads the run again. The Api and the Worker both write a run, so `ClimateRun.Version` is a concurrency token, and the Worker applies a restart or an end only to the run it read and only while that one goes on: a stop or a new start in between wins.

Demo mode runs no Worker, so `DemoClimateRunClock` in the Api asks the same planner: a restart counts as done at once, and an end switches the demo car's climate off.

### Walk-away locking

The car reports no key, so whether the driver walked away from a car left unlocked is inferred. The rule is one `AutoLockRule` per car (table `AutoLockRules`, keyed by the vehicle and loaded with it as `Vehicle.AutoLock`), which the Api saves through `GET/PUT /api/vehicles/{vin}/auto-lock`. `AutoLockPolicy` (Core) decides; `AutoLockService` in the Worker asks it about every car with the rule switched on, every minute.

The car is due to be locked when its engine is off, its newest poll says unlocked with every door, the boot and the bonnet closed, the rule's `DelayMinutes` since `LastParkedAt` have passed, and either of these holds:

- **The polls:** every poll since parking shows the car unlocked over at least 5 minutes (`ParkedProblem.Persists`, the rule behind the "left unlocked" alert). Only polls after `LastParkedAt` count: one from the drive would let the 5 minutes run out with the driver still in the seat. The gateway polls a parked car for about 10 minutes after the engine stops, so this lands 7 to 10 minutes after parking.
- **The phone,** when `UsePhone` is on: within the first hour after parking, one tracker (the app's own fixes from `PhonePositions`, or a Dawarich tracker linked to the car) has a fix near the parked spot and a newest fix, at most 3 minutes old, further away than `PhoneDistanceMeters` (its accuracy taken off). Near first and then far, so a phone that never was at the car does not lock it.

With `UsePhone` on, a phone also holds the lock back (`AutoLockState.HeldByPhone`): while any tracker's newest fix, at most 15 minutes old (`PhoneHoldMaxAge`), is within 30 m of the parked spot (`PhoneAtCarMeters`), neither rule locks, so a driver sitting in the parked car is not locked in. The age limit is that long because a phone that keeps still mostly stops sending fixes to Dawarich. The installed app's own fixes (tracker `app:`) hold for 3 minutes only (`AppHoldMaxAge`): on screen it sends one a minute even standing still, so silence means it was closed, most likely as the driver walked off; the radius is tighter than `PhoneDistanceMeters` so a phone in a house beside the car holds less often. The Worker reads the phone while the car is waiting or due, within the first hour, and logs each pass that a hold kept from locking.

A due lock is claimed first: `HandledParkedAt` is set to the parking it is for, through the rule's `Version` concurrency token, so it is sent once per parking even across a restart, and recorded as no answer until the car gives one. `AutoLockRunner` then sends `lock` through `IVehicleCommandClient` with `BusyCarRetry`, writes the line every command writes in `GarageStack.Commands` (naming walk-away locking instead of an account), records the outcome and trigger on the rule, and sends one push: `auto-locked` when the car confirmed it, otherwise `unlocked-parked`, whose **Lock** button tries again. `PushNotificationCheckService` holds its own `unlocked-parked` alert back while a lock is still to come, and after a confirmed lock for as long as the newest poll is from before it (`AutoLockPolicy.HoldsUnlockedAlert`).

## Trips

The gateway reports positions, not trips. `TripSegmenter` in Core cuts GPS fixes into trips. A trip ends when the car stands still for five minutes or no fix arrives for half an hour. A trip containing a jump faster than 250 km/h is thrown out as a positioning glitch, and one under 0.1 km never went anywhere. A trip that ends standing still ends at the first parked fix, which the car reports a poll after its last moving one, unless that fix is within 50 m (drift) or would mean a jump faster than 250 km/h. The Worker and the Api both use this one class, so they cannot disagree about where a trip starts and ends.

- **Saving.** `TripRecorderService` in the Worker runs `TripRecorder` every five minutes. It reads a vehicle's fixes from `Vehicle.TripsRecordedUntil` onwards, a week at a time, and saves every trip that no later fix can change, because the car has been parked for five minutes or nothing has arrived for half an hour. Then it moves that line up: to the first fix of the trip still being driven, or else to the end of what it read. The trips and the line are saved in one transaction. An install that has never saved a trip has no line yet, so the first run starts at the vehicle's first fix and saves its whole history.
- **Anchoring the start.** A car that sleeps while parked often reports its first fix of the next drive some way down the road. `TripSegmenter` remembers the last parked fix, across a quiet night too, and hands it over next to each trip (`TripSegmentation.ParkedBefore`). The recorder then lets `TripAnchor` decide whether the trip starts there: the spot must be 150 m to 30 km from the first fix, and the odometer must have moved at least 0.8 times the straight line and at most three times it, with a kilometre either way for whole-kilometre readings. That rules out ferries, tow trucks and GPS jumps. The parked fix may be hours old, so the trip leaves when the car woke up (the first report of any kind after the last half hour without one) when that fits the gap, and otherwise the gap at 25 km/h before the first fix, never before the parked fix. The first trip of a week finds its parked fix with `GetLastGpsFixBeforeAsync`, which the recorder hands to `TripSegmenter` when the car stood still in it by `TripSegmenter.IsParked`, the segmenter's own rule. Live trips the Worker has not saved yet are not anchored. Only new trips are: nothing rewrites the trips already saved.
- **Drives no poll caught.** A gateway that thinks the car is asleep polls it about once a day, so a drive started without the MG cloud waking the gateway can pass without a single fix: the car is last seen standing in one place and next seen standing in another. `TripSegmenter` hands such a drive over (`TripSegmentation.Unseen`) when the two spots are at least 1.5 km apart (a parked car's fix strays up to 700 m), no fix came for five minutes to two days in between (a car being driven is polled every minute or so, and a sleeping one daily, so a longer silence is the gateway being down), and at most one moving fix was caught on the way. A drive that went quiet again after that moving fix goes on to wherever the car is next seen standing. The car must stand at the new spot long enough to have parked: one first seen waiting at a red light drives on, and that trip may then be anchored to the old spot instead. Until the stop is settled the drive holds `OpenSince` back, so the next run cuts it again. The recorder saves it as a straight-line trip when `UnseenTrip` agrees: the odometer, read as the car stood at either spot, moved at least a whole kilometre and between 0.8 and 2 times the straight line, a kilometre either way. The distance is the odometer's, the spots are anchored points without a speed (so the trip has no speed figures), and the trip leaves when the car woke up if that fits, otherwise the odometer's distance at 50 km/h before it was seen. After saving trips the recorder raises `trip_completed`, so an open page picks up a drive the live list never had. The same drive leaves the car parked where it last stopped, as no engine start or stop was seen: the push check (`PushNotificationCheckService.ParkAfterUnseenDriveAsync`) parks it where its newest fix shows it standing, once the odometer confirms the distance by the same rule, instead of warning that it moved while parked. A car towed or carried adds little or nothing to the odometer, so that warning still goes out. No arrival push goes out for such a parking, since the fix can be hours late, and a drive with the engine unseen is no longer reported as a move, whoever drove.
- **Point sources.** A point the trip got this way carries `Source: "anchored"` (`TripPoint.Source`); a fix the car reported while driving has none, and the field is left out of the JSON then, so trips saved before it existed read the same.
- **Storage.** A trip is saved together with its fixes (`Trip.PointsJson`), so showing it does not mean reading and re-cutting raw telemetry. A unique index on `(VehicleId, StartedAt)` turns any slip in the line into an error rather than a duplicate.
- **Serving.** The Api's trips endpoint goes through `TripRepository`. It serves the saved trips from before the line, and cuts everything after the line live; the trip being driven always comes from that live part. The line is read first, and only saved trips from before it are served: otherwise a save landing between the two reads would show its trips twice.
- **Summaries.** Every trip carries the figures read off its fixes (where it ended, top speed, average speed while moving and how many readings that average covers), so a caller that only needs those asks for `?points=false` and gets no fixes at all. The statistics page works from these. `GET .../trips/latest` answers with the newest trip alone, the one being driven if there is one, and is what the dashboard asks for. The dashboard fetches it when the page opens, so while the car drives the maps draw the route on from its last fix with the positions the live readings bring (`utils/liveTrail.ts`, kept in the vehicle store), instead of the car leaving its route behind.
- **Compact fixes.** The map asks for `?format=compact` (`CompactTripDto`): the same trips with their fixes as an encoded polyline at six decimals (`PolylineCodec`, about 10 cm), the milliseconds from each fix to the next, and the speeds. A month of driving is about half the download of an object per fix, and nothing is rounded away that the map uses. `vehicleApi.trips` unpacks it into the plain shape, so nothing past the client sees the difference. It is opt-in, so a script reading the plain format with an API token is not affected.

The frontend sees one list and can tell the two kinds apart only by `id`, which is null for a trip that has not been saved yet.

### Trip log

The trip log (`/trip-log`, `TripEndpoints`) shows only saved trips, because only a saved trip has somewhere to keep what the driver records about it.

- **Odometer.** The recorder stores a reading for each end of a trip as it saves the trip. The start reading is the last one at or before the trip's start, the anchored one when it has one. The end reading is the last one up to five minutes after the trip's end. The car reports its final mileage a poll or two after it stops, and the next trip cannot start within those five minutes. The odometer only counts up, so the latest reading is the reading at that moment (`ITelemetryRepository.GetOdometerAtAsync`).
- **Addresses.** `TripPlaceService` looks up both ends through `GeocodeService`, so it shares that cache and its budget of three upstream lookups per request. It then stores the answers on the trip (`StartPlaceJson`, `EndPlaceJson`). The geocode cache forgets a place after 90 days, which is too short for a log kept for a year or more. A "nothing mapped here" answer is shown but not stored, so the trip gets its address once OpenStreetMap has one. The browser asks in rounds until every end is known, the same way the map's trip list does, and stops when place names are switched off.
- **Hiding and joining.** `Trip.IsHidden` keeps a trip out of `GetTripsAsync`, `GetSummariesAsync` and `GetLatestAsync` (the map, the statistics and the dashboard); the log still lists it so it can be shown again, and the browser leaves it out of the totals and the export. A hidden trip is kept rather than deleted, so a migration that records trips again cannot quietly bring back what someone removed. `MergeWithNextAsync` joins a trip with the next saved one in one transaction: the first keeps its id and takes the second's end, fixes, odometer reading and end address, and the second is removed. A purpose someone chose survives the join; an automatic one is worked out again from the new ends. Before it changes anything, a join keeps both trips exactly as they were in `Trip.JoinedFromJson` (a `TripJoinSnapshot`, every column of each), and `UnjoinAsync` (`POST .../trips/{id}/unjoin`) puts them back: the first row as it was, the second inserted again under its own id, so links to it still work, and a phone backfill already past that id goes back for it. It is refused (`trip.unjoinOverlaps`) when an edit since the join let another trip move into the time the two would take again. What changed on the joined trip since is lost, and a purpose nobody chose is worked out again from home and work as they are now (`TripUnjoin`). The first trip's own snapshot is part of the new one, so joins in a row undo one at a time. Trips joined before this column existed cannot be undone. What the joined trip holds (the distance with the hop across the stop, both notes, the purpose, hidden or not, the phone and edit state) is `TripJoin.Join` in Core, which the demo's repository calls too. `TripRepositoryContractTests` runs the same steps (hide, join, undo a join, edit, reset) on the real repository and the demo's and requires the same trip log and map from both, so a trip feature built on one side only fails there.
- **Editing a route.** `GET .../trips/{id}/editor` gives the route editor a saved trip's points, the points as recorded once it was edited, where the car stood before it (its last parked fix after the trip before, or that trip's end, with the time it left from `TripAnchor`) and after it (its first fix once parked, or the next trip's start), and the times the points must stay within: the trip before's end and the next trip's start or the recording line. `suggestion` is set when the spot before is 150 m to 30 km from the start, the same limits anchoring uses, so a trip saved before anchoring existed can be fixed with one tap. `PUT .../points` replaces the whole route; `TripEdit.TryBuild` checks it (2 to the recorded count plus 200 points, valid coordinates, times that never go backwards, no overlap, no step over 250 km/h) and decides the sources itself: a point that is not one the car recorded (same position, within a millisecond) is `manual`. `Trip.PointsJson` is always the current route, so the map, the statistics, the export and Home Assistant read an edited trip like any other. The recorded route goes to `Trip.OriginalPointsJson` on the first edit, and `POST .../points/reset` puts it back. A save, a reset and a join each read and write the trip in one repeatable-read transaction, so when the Worker's phone fusion rewrites the same trip in between, PostgreSQL refuses the later of the two: the API answers 409 `trip.changed` and the fusion tries again on its next pass. A save works out the distance, ends and speed figures again, clears the address of an end that moved more than 50 m and labels a purpose nobody chose again, but keeps the odometer readings: the log counts what the car counted. Joining an edited trip keeps the two recorded routes joined, so a reset keeps the join. The demo keeps edits in memory.
- **The route editor page** (`/trips/:id/edit`, `TripEditView`) is opened from the pen on a trip's route preview in the trip log, or from under the selected saved trip on the map. It is a page rather than a dialog, because panning a map inside a scrolling bottom sheet fights the scroll on a phone. On a phone the map fills the screen above a bar with the controls; from 1024 px the controls sit beside it. `TripEditMap` draws the recorded route faint and dashed under the edited one, with 44 px start and end markers that can be dragged, though tapping the map is the main way to move them. `TripEditPanel` holds the controls. The editing itself is in `useTripEditor` and `utils/tripEdit.ts`, which hold no Leaflet. The car's own fixes are never moved: moving the start or end past one adds a placed point in front of it or after it, with a time at 25 km/h, and a fix can only be removed. An added point gets a time as far between its neighbours as it lies along the segment. Every step goes on an undo stack. Saving a route that is back as recorded calls the reset endpoint rather than storing an edit.
- **Dashed stretches.** Wherever a trip's line runs to or from a point with a source, the map draws it dashed (`utils/tripSources.ts`, a line in the map's own colour laid over the trip's). It follows the snapped line between the points' vertices once there is one. The compact format carries the sources in `sources`, and `unpackTrip` puts them back on the points.
- **Automatic purposes** come from one rule, `CommuteRule.AutomaticPurpose`, which the recorder, a join, an unjoin, a route edit and the places endpoints all call, so they cannot disagree. A trip between home and a work place is a commute. Failing that, the nearest place of any kind the trip ends within decides (`CommuteRule.NearestPlace`, the oldest on a tie): an other place (`CommutePlaceKind.Other`, which has a required name and purpose) gives its `Purpose`; home or a work place, which carry no purpose of their own, hand over to the start, which counts only when the nearest place it starts within is an other place. A trip that ends at no saved place stays unclassified. `RelabelCommutesAsync` runs the rule again over the trips nobody chose a purpose for whenever a place changes, and returns how many it labelled and unlabelled. A place's purpose is stored by name in `CommutePlaces.Purpose`; a vehicle can have `CommutePlaceLimits.MaxPerVehicle` (30) places.
- **Purpose and notes** are the only other fields a driver changes. The purpose is stored by name and travels as `business`, `commute` or `private`. `TripPurposeJsonConverter` refuses numbers, which the stock enum converter would accept.
- **The page** (`TripLogView`) keeps its period and the hidden trips switch behind the header's filters button (`TripLogFilterPanel`, the `ToolbarPanel` the map and statistics use) and names the period under its title. The totals per purpose come from the trip log store; the driving figures (time, average and longest trip, average speed) open in `TripLogSummaryModal` from the "All trips" card. From 1024 px (`WIDE_MEDIA_QUERY`) the selected trip's `TripLogDetail` stands in a sticky panel beside the list, and below that in a `DetailModal`; `useListDetail` picks which trip, the newest until another is picked. The list, its two-line rows, the panel and the detail's figure tiles (`DetailFigureList`) are styled by `listDetail.css`, which the charge history shares. The panel starts below the totals, so `useRoomBelow` measures the room from its top to the bottom of the scrolling column on scroll, resize and content changes, and sets it as `--room-below`, which `listDetail.css` caps the panel's height with. What does not fit scrolls inside the panel, never past the bottom of the window. The custom property is set through the CSSOM, which the Content Security Policy allows; a `style` attribute in the markup it does not. The route preview in the detail (`TripRouteMap`) frames the route and both of the trip's own ends, in quarter zoom steps, and keeps the room under its edit and map buttons only when the trip reaches them. Its ends carry the pulsing dot and the flag of the map page (`utils/tripMarkers.ts`, `assets/tripMarkers.css`). Its centre is a copy taken once: vue-leaflet sets the view again whenever the `center` it is given changes, and a new array on every render undid the framing.
- **Export** lives in the settings (`TripLogExportSetting`, `useTripLogExport`) and is built in the browser (`utils/tripLogCsv.ts`). It reads the period's trips itself rather than through the trip log store, so exporting never changes what the trip log page shows, and looks up the missing addresses first through the same rounds the page uses (`utils/tripLogPlaces.ts`). Closing the settings stops the lookup and saves nothing. Fields are separated by commas in English and by semicolons in Dutch, Spanish and Portuguese, where the comma is the decimal separator. The file starts with a UTF-8 byte order mark for Excel. Text that a spreadsheet would run as a formula gets a leading apostrophe.

The `AddTripLog` migration clears the trips saved before it and resets the recording line, and the Worker saves them again with their new columns. Nothing is lost: until that migration, nothing a driver could enter was kept on a trip.

### Charge history

The charge history page (`/charge-history`, `VehicleEndpoints`) rebuilds sessions from telemetry rather than storing a second history table. `GET .../charge-sessions` takes a period (`from`/`to`, the last 90 days by default, at most 366) and `TelemetryRepository` reads that period's charging-state, state-of-charge, odometer, battery-energy, power and GPS readings, plus two days either side so a session crossing an edge is seen whole. `ChargeSessionHistory` opens a session where `drivetrain/charging` turns true and closes it where it turns false, and takes the gateway's `charging/lastStart` and `charging/lastEnd` times when they fit between those readings. A row whose `refresh/lastChargeState` stamp is older than one already seen is a retained message the gateway or the broker published again, and is skipped, so it cannot reopen a charge that ended. The list carries the peak power but not the curve: `GET .../charge-sessions/power?from=&to=` gives one session's readings when it is picked (`useChargePower`, which keeps a finished session's curve). The page is laid out as the trip log: two-line rows (`ChargeSessionItem`) with when, the duration, the charge levels, the peak power and the energy, and the picked session's `ChargeSessionDetail` beside them from 1024 px, or in a dialog below that, with where it charged, the odometer, the driving since the charge before and the power curve. Power is in kW. The gateway sends the onboard charger figures in watts and the Worker stores kW since #574, so `ChargerPower` reads a figure above 50 as watts from an older row. `ChargerPower` picks the single- or three-phase onboard charger figure, whichever is closer to the battery's own power (`drivetrain/power`), since the gateway works out both from one voltage and current and only one is right; on DC the onboard charger reads zero and the battery's power is the charge. A plain hybrid gets no sessions (`ChargeSessionHistory.Applies`) and no menu entry. Battery kWh is the gateway's `drivetrain/soc_kwh`, which is MG's nominal 72.5 kWh pack scaled by the state of charge on anything but a BEV series the gateway knows. The browser (`utils/chargeSessions.ts`, `trustedBatteryKwh` in `utils/energy.ts`) shows kWh from a configured capacity (`HV_BATTERY_CAPACITY_KWH`) when there is one, else only on a BEV, and the consumption since the last charge only on a BEV, whose distance is all electric. Once telemetry is compacted (`TELEMETRY_FULL_DETAIL_DAYS`), older sessions come from 15-minute readings, so a short one can disappear and curves are coarser.

### Distance since the last charge

Some cars send a distance-since-last-charge counter (`mileageSinceLastCharge`, which starts again from zero when a charge ends) and some never do. For a car whose merged snapshot has none, `TelemetryRepository.GetCurrentStateAsync` fills it in from the odometer, and sets `MileageSinceLastChargeCalculated` so the dashboard shows the figure with an approximate sign. The flag is `[NotMapped]`: it is not stored, and `TelemetryFields` and the data export leave it out. A counter the car reports is kept, unless it reads more than 2 km beyond what the odometer moved since the charge ended (`DistanceSinceCharge.UseOdometer`): no car drives further than its odometer moves, and some fill the counter with the distance since delivery (issue #848), as they do the day counter (`DayDistance`). The odometer's figure then takes its place, with the flag set. Only what a screen shows reads the current state: `/status`, the widget and the SignalR live updates. The Worker reads `GetMergedLatestAsync`, which leaves the figure out, so it never pays for the lookup. The figure is worked out on a copy, so the merged snapshot in the cache stays what the readings say. The rules live in `DistanceSinceCharge` (Core):

- The figure is the odometer now less the odometer where the car's last charge ended, to a tenth of a kilometre. An odometer that went backwards, or a car with no charge to count from, gives no figure and the card stays hidden.
- The end of the last charge is the latest of three signs. The end time the car reports (`charging/lastEnd`). The last reading that showed the car charging, dated by its poll's own stamp (`refresh/lastChargeState`) when that is older than its row, as for charge sessions, so a gateway that starts again does not move it. And a charge no poll caught, found from the state of charge alone. A charge still going counts as ending now, so it reads zero. A time more than five minutes ahead of now is not believed.
- A charge that shows only as the state of charge going up: the gateway reads a parked car rarely (after a short spell it polls once a day), so a charge can start and end between two reads. Readings at one odometer value are a car that stood still, and a climb of 2 points or more above the lowest of that stretch (`MinimumSocRisePercent`) is a charge, at that odometer. One point is enough when the climb ends at a full battery (99.5 % or more). The 2 points are well clear of what a parked car does in the stored readings, which is tenths of a point at most. A new odometer value starts a new stretch, so driving, which regenerates and wobbles the figure, never counts, and neither does a charge with the car driven before the next read.
- Only a car known to plug in, a BEV or a PHEV (`VehicleTypeHelper.CanCharge`, after the user's override), gets a figure. A plain hybrid gets nothing: an engine topping its battery up at a standstill would look like a charge, and it never charges from a plug. Neither does a car whose drivetrain is not known yet, since it could be a plain hybrid.
- The lookup reads outward through `DistanceSinceCharge.SearchWindows` (7, 30, 120 and then 400 days) and stops at the first window that holds a sign of a charge, so a car that charges often reads a week of readings and only one that rarely or never does reads the whole lookback. An end time the car reports only counts when the time itself is inside the window, so a zero or an epoch there says nothing. The state-of-charge scan reads the readings after the last known charge, and never further back than 90 days (`SocRiseLookback`), which is also how far it reads when no charge is known. Telemetry is always kept in full detail for at least that long.
- The odometer found is cached for a minute, and a missing charge for two, because the lookup that finds nothing is the one that costs most. The merged snapshot has its own five-second cache on top.
- The figure is a distance, not a rate. Where it was worked out, what divides by it or sets it against the car's own energy counter (the dashboard's efficiency since the last charge, the widget's `electricSharePercent`, the Statistics page's electric share) uses it only when the car reported it itself.

### Phone GPS (the app and Dawarich)

A car that reports a position every few minutes leaves gaps a phone can fill. The Worker's `PhoneFusionService` adds phone positions to saved trips from two sources: those the installed app sends while it is on screen, which need nothing configured, and, when `DAWARICH_URL` and `DAWARICH_API_KEY` are set, those of the driver's own [Dawarich](https://dawarich.app) instance. [`PHONE_GPS.md`](PHONE_GPS.md) covers the setup; this is how it works.

- **From the app.** `usePhoneGpsRecorder` (mounted in `App.vue`) follows `navigator.geolocation.watchPosition` while the installed app is in view, the user is signed in and both device-only settings, `keepScreenOn` and `recordPhoneGps`, are on (`localKeys` of the UI settings, so they never reach the account). A web page gets no location in the background, which is why it needs the screen held on (`useScreenWakeLock`). `utils/phoneGps.ts` keeps a fix when it is at least 50 m accurate, five seconds after the last one, and either 10 m away or a minute later, and queues it per car in localStorage (at most 6,000, oldest dropped first), so a dead spot loses nothing. The queue goes out every 30 s, or at 100, in batches of at most 500 to `POST /api/vehicles/{vin}/phone-positions` under a random tracker id the device made for itself (`phone-positions` rate limit, 30 a minute; a session only, never a read-only token). A 400 or 404 drops the batch, anything else keeps it for the next round; signing out forgets the queue. `PhonePositionBatch` in Core refuses a batch with a malformed position and quietly leaves out positions older than 7 days or more than 5 minutes ahead. `PhonePositionRepository` stores each tracker's moment once (unique on vehicle, tracker and time), so a batch sent again stores nothing, and puts a `NoMatch` trip that a new position falls inside back to `Pending`. Housekeeping removes positions after 30 days (`PhonePosition.KeptFor`). nginx's `Permissions-Policy` allows `geolocation=(self)` for this.

- **Linking.** `VehiclePhoneTrackers` holds the trackers (Dawarich's device ids, at most 10) linked to a car, each with the time it was linked. `GET`/`PUT /api/vehicles/{vin}/phone-trackers` lists and replaces them; the list also offers trackers Dawarich saw in the last 30 days, cached for five minutes. `/api/dawarich/status` checks the URL and key. Both go through the `dawarich` rate limit (12 a minute).
- **Which trips.** Every three minutes the service takes up to 10 trips that ended at least `DAWARICH_FUSION_DELAY_MINUTES` ago (15 by default, so the phone app has uploaded), are neither edited nor hidden, are not looked at yet (`Trip.PhoneFusion` null) or `Pending`, and either have a Dawarich tracker linked before the trip started (any linked one for a `Pending` trip), only while Dawarich is configured, or hold a position from the app between their start and end. The app's positions need no link: the phone recorded for that car, and the match decides. Their fixes count as tracker `app:` plus the device's id, beside the linked Dawarich trackers'. A trip from before the link is only fused on request: `POST .../phone-trackers/backfill` stores a `PhoneBackfillRequests` row for the car, and each pass marks the matching trips `Pending`, 500 at a time.
- **Matching.** `TripPhoneFusion` in Core decides, with no I/O. A tracker counts as being in the car when at least two of the car's own fixes, and at least 70% of those it can pair with a phone fix (within 60 seconds, interpolated between fixes up to two minutes apart), lie within 300 m, or twice the phone's stated accuracy if that is larger. Fixes less accurate than 50 m are ignored. The tracker that agrees best wins. Its fixes are added as points with source `phone`, except within 20 seconds of a car fix, which always takes precedence. When the car stood at a known parking spot (an anchored first point, or the last parked fix or the end of the trip before, within its departure window) and the phone left from within 200 m of it, the trip may start earlier, from the phone; it never starts before the trip before ended.
- **Saving.** The result is applied with the same `TripRouteUpdate.ApplyAsync` as an edit, so distance, ends and speeds follow. `CompleteAsync` runs serializable and checks again that the trip is unedited, still has the route that was matched, and that the trackers are still linked; otherwise it saves nothing and the trip comes back on a later pass. A route edit, reset or join racing it is refused the same way from the other side (see *Editing a route* above).
- **States** (`Trip.PhoneFusion`, with `PhoneFusionAt` set by every outcome):

  | State | Set by | Means |
  | --- | --- | --- |
  | none | recording | not looked at yet |
  | `Pending` | the backfill pass | asked for again, regardless of when the tracker was linked |
  | `Fused` | a pass | phone points were added |
  | `NoMatch` | a pass | no linked phone travelled with the car, or it added nothing |
  | `NotLinked` | a pass, or unlinking every tracker | the trackers changed while it ran, or none are left |
  | `Failed` | a pass | the trip's points cannot be read, Dawarich refused the request in a way it will repeat, or five passes failed while Dawarich itself answered |

  Joining two trips keeps `Fused` when either was fused, and otherwise starts the joined trip over as never looked at. An edited trip is never fused again.
- **When Dawarich is down.** A rejected key pauses fusion for 30 minutes and logs once; Dawarich not answering its health check pauses it for five. The app's positions wait as well, since fusing a trip without its linked Dawarich tracker would settle it before that phone's points could be added. Answers are capped at 4 MB.
- **Display.** Phone points are drawn dashed like other points with a source (*Dashed stretches* above), with a key saying so (`PhoneSourceKey`). On the map page they are a layer (`phoneGpsEnabled` in the map settings, offered once a loaded trip has phone points): off, `MapView` hands the map each trip through `withoutPhonePoints` (`utils/tripSources.ts`), so the line, the heatmap and the snapped line all follow the car's own fixes, while the sidebar keeps the trips as saved. The copy carries its own `pointCount`, which the snapped-line cache keys on. The demo fuses two of its trips with `TripPhoneFusion` (`DemoTrips.PhoneTrips`), so the dotted stretches and the layer show without a car. `phoneFusionAt` is part of a trip log entry, so a trip's cached route is fetched again once it is fused.

## The Dutch registration (RDW)

With `RDW_ENABLED`, a car's Dutch plate (`Vehicle.LicensePlate`, entered by the user: neither the
gateway nor SAIC reports it) is looked up in the RDW's open data, three Socrata datasets on
`opendata.rdw.nl` asked by plate. `RdwApiClient` sends nothing else, and refuses before sending
anything while the feature is off.

- **The lookup.** `RdwRefresher` asks for the registration (`m9d7-ebf2`: the APK date, the WAM
  insurance and the open-recall flag), then the recall statuses on the plate (`t49b-isb7`: O for
  open, P once the manufacturer reported the repair), and the details (`j9yg-7rg9`) only of codes
  it has not seen before. A plate the RDW does not know comes back as an empty array, saved as "not
  found" rather than as an error. A failure keeps the last good answer and records why
  (`LastError`). The result is one `RdwVehicleInfo` row per vehicle, its recalls a JSON array.
- **Who looks.** The API looks a plate up the moment it is entered (`PUT .../license-plate`), so the
  card has something to show at once; `RdwSyncService` in the Worker looks every hour for lookups
  older than `RDW_REFRESH_HOURS`. Both go through the same refresher and the same row.
- **Notifications.** Only the Worker sends them, from the saved row whoever wrote it. A recall is
  pushed once, while open: it keeps when it was first seen and when it was pushed (`FirstSeenAt`,
  `NotifiedAt`) across every lookup, so a change from O to P is no news, and a save from a lookup
  that started before a push keeps that push's mark. The APK reminders a month and a week ahead and
  the expired one name the APK date in their category, so each fires once per date and a renewed
  APK starts afresh; days are counted between calendar dates in Amsterdam (`ApkReminder`), never in
  24-hour spans. The expired APK and a car without insurance repeat at most monthly through the
  cooldown gate. Nothing is pushed from a lookup older than two refresh intervals: an APK renewed
  while the RDW could not be reached must not be reported as running out.
- **In the browser.** `stores/rdw.ts` reads the lookup with the rest of the dashboard and learns
  from that first answer whether the deployment looks plates up at all. The plate field
  (`LicensePlateInput`) writes a plate the way the car has it: `utils/licensePlate.ts` puts a dash
  wherever letters change to digits and splits a group of four in two, which covers every Dutch
  side code. The API stores it without the dashes (`LicensePlate.Normalize`), as the RDW keys it.
- **Off.** Both endpoints answer 404 with `rdw.disabled`, which is how the browser learns to leave
  out the plate field, the card and the notification type; the Worker job stops before its first
  pass. Demo mode switches it on with a stand-in client (`DemoRdwClient`), so no plate leaves there
  either.

## Weather forecast

A parked car is not polled after its first minutes (see [Walk-away locking](#walk-away-locking)), so it cannot say what the weather is doing now. With `WEATHER_ENABLED`, the Worker asks Open-Meteo instead, through `IWeatherClient` (`OpenMeteoApiClient`): the hourly temperature, precipitation and its probability for two days, for the parked spot rounded to two decimals (about a kilometre). Each rounded spot is asked at most once an hour (`IMemoryCache`), a failed request keeps it quiet for ten minutes, and a failure only ever means "no forecast": the client never throws for one, since a forecast only refines a decision that has a default. Off, it sends nothing and answers null. Demo mode answers with `DemoWeatherClient`, a fixed winter day that freezes before dawn and showers in the afternoon.

`WeatherAlertService` (Worker, every 15 minutes, not started while the forecast is off) warns about rain on a car parked with a window open: the windows come from the polls the parked checks read (`ParkedProblem.Persists`, the sunroof left out), the rain from `RainOnOpenWindows` (at least 0.3 mm and a 50 % chance in the hour now or the next), once per parking in the `rain-windows-open` category. The browser learns whether to offer that type from `GET /api/weather`.

## Data kept over time

Telemetry is the one table that grows with every poll. The Worker's `HousekeepingService` runs every six hours and keeps it in check.

- **Compaction.** Telemetry older than `TELEMETRY_FULL_DETAIL_DAYS` (a year by default) is folded into one row per quarter of an hour by `TelemetryCompaction` in Core. It is the same last-value-wins merge that folds a poll's messages into one row, over a longer window. Each window keeps its last row, filled in with the newest earlier value of every field that row lacks. "The latest reading at or before a moment" (the odometer, the last position, a schedule the car reported once) therefore answers the same at the end of every window, and never with a reading taken later. A window is cut in two where a counter that starts again from zero drops (the day's distance and energy, the counters since the last charge, the journey distance), so the total of each day and each charge survives. A quarter of an hour divides every UTC offset, so a window never spans the car's local midnight.
- **The line.** `TelemetryCompactor` works through a whole UTC day at a time from `Vehicle.TelemetryCompactedUntil`, and saves each day together with the line in one transaction, so a run can stop anywhere and the next one carries on. It never passes `TripsRecordedUntil`: the trip recorder still needs every fix it has not cut into trips. A vehicle that has never recorded a trip is not compacted at all. Saved trips keep their own fixes (`Trip.PointsJson`), so compaction changes nothing about them. It does mean old trips can no longer be cut again from telemetry, one more reason never to clear saved trips in a migration.
- **What it costs.** Nothing in the app reads finer detail than this past 90 days. The map asks for 90 days at most. The statistics page reads any period, up to ten years, but folds every reading into its day (`DailyStatsBuilder`), and a day's averages and counter totals come out the same from quarter-hour rows. That is why a lower setting is raised to 90. What is lost is the order of events within a quarter of an hour, such as a short charge that started and stopped inside one.
- **Caches and deleted notifications.** The same job removes place names and snapped trips a day after they expire: nothing reads an expired one, and a lookup may be refreshing it at that moment. It removes notifications the user deleted once they are 30 days old; the notification cooldowns read that history, deleted rows included, at most a week back. Map POI tiles are left alone, because the map shows an expired tile's stations while it fetches the tile again.

PostgreSQL reuses the space of removed rows for new ones rather than handing it back to the disk. To shrink the database files after the first compaction of a long history, run `VACUUM FULL "TelemetrySnapshots";` once. It locks the table for as long as it runs, so pick a quiet moment.

## Projects under `src/`

| Project | Contains | Depends on |
| --- | --- | --- |
| `GarageStack.Core` | Domain models (`Models/`), repository/service interfaces (`Interfaces/`), and pure helpers with no I/O (`Helpers/`) - the shared vocabulary every other project builds on. | nothing (leaf project) |
| `GarageStack.Data` | EF Core: `AppDbContext`, migrations, concrete repository implementations, and `Demo/` (in-memory fakes used when `DEMO_MODE=true`). | `Core` |
| `GarageStack.Worker` | The MQTT-ingestion process: `Mqtt/MqttConsumerService` and the message handlers beside it, plus the periodic jobs (maintenance reminders, POI pre-caching, push-notification checks, the slow-puncture check over two weeks of tyre pressures, saving finished trips, housekeeping and telemetry compaction, climate schedules, RDW lookups, phone GPS fusion from Dawarich, and the heartbeat the API's readiness check listens for), each a `PeriodicBackgroundService`. | `Core`, `Data` |
| `GarageStack.Api` | ASP.NET Core minimal APIs (`Endpoints/`), the OpenAPI document and its reference page (`Reference/`, see [API.md](API.md)), the SignalR hub (`Hubs/`), and Api-only services (outbound MQTT publishing, POI/charging-station lookups, the Postgres-LISTEN-to-SignalR bridge). | `Core`, `Data` |
| `GarageStack.Tests` | xUnit tests across all of the above. | all four |

## Configuration

Deployments configure GarageStack through environment variables named for people (`MQTT_HOST`, `OIDC_AUTHORITY`), not in .NET's `Section__Key` form. `EnvironmentAliases` ([src/GarageStack.Core/Configuration/EnvironmentAliases.cs](../src/GarageStack.Core/Configuration/EnvironmentAliases.cs)) is the one table that maps each name onto its setting; both hosts add it as their last configuration source. An empty variable counts as unset, and a setting given by its own key wins over the name, which is how the all-in-one entrypoint passes the values it derives. The compose files therefore pass the variables straight through, and the defaults live in the code. `EnvironmentAliasesTests` fails when `.env.example`, the Unraid template or a compose file mentions a variable that is neither in the table nor consumed by the deployment itself.

The upstream clients and the push sender take typed options (`GeocodingOptions`, `MapMatchingOptions`, `OverpassOptions`, `OpenChargeMapOptions`, `RdwOptions`, `VapidOptions` in `Core/Configuration`), each built once by a `From(IConfiguration)` that reads blank values as defaults. The operator-facing list of every variable is [CONFIGURATION.md](CONFIGURATION.md).

## Errors

Every error the API answers with is a ProblemDetails body. Refusals the browser can explain carry a `code` beside the English `detail` (`maintenance.nameRequired`, `command.invalidValue`, `csrf.originNotAllowed`), built through `ApiProblems` in the Api. The frontend's `ApiError` keeps that code, and `useErrorMessage` shows the translation under `errors.codes.<code>` when there is one, else a message for the status, so a validation message reaches the user in their own language. A new refusal needs its code in both `en.json` and `nl.json`.

Errors the other way round, the ones the web app runs into in someone's browser (a component that throws, a promise nobody awaited), are posted to `/api/client-errors` by `utils/errorReporting.ts` while someone is signed in, and the API logs them as `Browser error on <page>`. Each distinct message is sent once per page load and at most ten per load; the API caps the size, keeps every field on one line and rate-limits the endpoint.

## Logs and the data export

- **Log files.** Both services log through Serilog to the console and to a daily rolling file (`logs/api-*.log`, `logs/worker-*.log`, rolled early at 100 MB, `LOG_RETAINED_FILES` kept), set up once in `HostingExtensions.AddGarageStackSerilog`. Successful requests are Debug; refusals, slow answers and failures are logged.
- **Log viewer.** `GET /api/logs` reads entries back out of those files with `LogFileReader`, a page at a time. Each page comes with two cursors, a byte offset per service's file: `older` goes back as `before` for the page under it, read backwards from there only as far as fills the page, so the whole retained history scrolls at one page's cost per request; `newer` goes back as `after`, and live mode reads only what was written since (more than a page of it starts the list over, `reset`). Entries below the chosen level are skipped without being decoded. The API reads its own folder and the Worker's from `LogFiles:WorkerDirectory` (`WORKER_LOG_DIRECTORY`): Compose mounts the Worker's log volume there read-only, the all-in-one image points it at `/data/worker`.
- **Export.** `GET /api/export` (`DataExport`) writes one zip to a temporary file and sends that: JSON per kind of record, and every telemetry row as CSV, streamed from the database rather than loaded. It is rate-limited to a few downloads a quarter of an hour.
- **Diagnostics.** `GET /api/diagnostics` (`DiagnosticsExport`) builds a smaller zip the same way, made to be attached to a public bug report: the version, platform, which optional parts are switched on, the health checks with their reasons and whether the gateway is signed in to the MG account; per car its model, series, detected drivetrain, the battery size set for it (and the one that counts) and configuration codes; the last 7 days of telemetry without the position, elevation, speed and heading columns; and the last 7 days of Warning and up from both services' logs. `DiagnosticsRedaction` names the cars car-1, car-2, ... (full VINs and the shortened ones the logs write) and replaces plates, email and IP addresses (not loopback), the host and query of URLs, dotted host names before a port (a connection error names a self-hosted service), the name and groups in single sign-in lines, the account name in home folders, coordinate-like numbers and the POI map tiles the logs name (`(82,-18)`, half a degree each, which together show where the car drives). Session only and under the export's rate limit.

## The MCP server

`src/GarageStack.Api/Mcp/` makes the API a Model Context Protocol server at `/api/mcp` (the official C# SDK, Streamable HTTP, stateless: every call is a POST that stands alone), so an assistant can read the car. Operator-facing documentation is in [`MCP.md`](MCP.md).

- **Signing in.** A read-only API token only: the endpoint's authorization policy names the token scheme, so a session cookie gets 401. `ApiTokenAuthentication.Refusal` lets a token POST there and nowhere else.
- **Reading only.** The tool classes are registered one by one in `McpSetup` and call read methods only. `McpToolsTests` pins the list of tool names and checks each is marked read-only, so a new tool is a decision, not an accident. Nothing that calls an outside service (place lookups, POIs, charging stations) is offered.
- **Thin tools.** Each tool resolves the car and the period through `McpContext` (the VIN may be left out with one car; days are local to the asked zone or the server's `TZ`, by the same `DateRange` rules as the REST endpoints) and calls the services the endpoints use: `VehicleFactsService`, `DrivingSummary`, `VehicleEndpoints.GetTyreHistoryAsync`, `MaintenanceEndpoints.ToDto`, `RdwEndpoints.ToDto`. Their answers are compact records with the units in the names, times to the second in the local zone and nulls left out, because a small local model reads every token. A mistake throws `McpException`, whose message says what to send instead.
- **Logging and limits.** A call-tool filter writes one line per call (tool, token name, outcome, duration; never arguments or results, which hold positions), and the `mcp` rate-limit policy holds one address to 60 calls a minute. The endpoint is left out of the OpenAPI document.

## Caching

There's no Redis (or other external cache) in the stack, by design rather than oversight: this
is a single-instance, single-user deployment, so a distributed cache buys nothing a
process-local one doesn't already provide. The caches, each in memory or in Postgres:

- `ITelemetryRepository.GetMergedLatestAsync` (the hot path behind `/status`, the homepage
  widget, and every SignalR broadcast) uses a short-TTL `IMemoryCache` entry, invalidated
  immediately on every telemetry write so it can never serve data older than the write that
  triggered a SignalR broadcast.
- `ITelemetryRepository.GetDailyStatsAsync` (the statistics page, the tyre history and the
  slow-puncture check) keeps each finished day in `IMemoryCache`, per vehicle and time zone, and
  reads only the span from the first day it lacks to the last: a page opened again reads today
  rather than the whole period. A finished day cannot change, since every row is stamped when it
  arrives; a day counts as finished an hour after its local midnight, which covers the merge
  window folding a message just after midnight into a row stamped before it.
- Map POI tiles (charging stations, fuel stations, service areas, speed cameras) are cached in Postgres itself
  (`PoiCacheTile`/`PoiItem`), not in memory, since that data needs to survive process restarts
  and be queried by bounding box - a job a plain in-memory cache isn't suited for anyway. The
  brand filter list is a DISTINCT over the `Brand` column, extracted from the upstream metadata
  at ingest, with a short in-memory cache on top that every tile upsert invalidates.
- RDW lookups (`RdwVehicleInfo`) are kept in Postgres, one row per vehicle, and asked again only
  once they are older than `RDW_REFRESH_HOURS`; see [The Dutch registration (RDW)](#the-dutch-registration-rdw).
- Reverse-geocoded place names (`GeocodeCacheEntry`) are cached in Postgres for the same reason,
  keyed by a per-precision coordinate grid plus language. Nominatim's usage policy requires
  caching rather than re-requesting, and a 90-day TTL is honest for data that changes when a
  street is renamed. Only the cache key is quantised to the grid; the coordinate sent upstream is
  the caller's own, so an answer describes the real spot rather than a grid corner.
- Snapped trip lines (`MapMatchCacheEntry`) are cached in Postgres too, keyed by a hash of the
  fixes that were sent rather than by vehicle or timestamp: a finished trip is the same trace
  however often it is selected, and two browsers looking at it share one row. The line is stored
  as an encoded polyline, which keeps a few thousand vertices to a few kilobytes both in the table
  and on the wire. The speed limits along it travel beside it as run-length pairs (`SpeedLimitRuns`)
  for the same reason: a limit holds for a whole stretch of road, so a trip is a few dozen runs
  rather than a value per vertex. `MapMatchDefaults.CacheVersion` is part of the trace hash, so
  asking the matcher for something new (as the limits did) leaves the older rows unreachable instead
  of serving answers that no longer hold everything the client expects.
- The status query's fallbacks are index-backed. Charging and heating schedules are only
  published when the user changes one, so most vehicles have no such row at all: a filtered index
  (`IX_TelemetrySnapshots_VehicleId_RecordedAt_Schedule`) keeps that lookup from reading the
  entire history on every cache miss, which is after every telemetry write.
- Session revocation (`TokenRevocation`) is checked by the cookie handler on every authenticated
  request. The answer is cached in memory: a revocation made by this process is written to the
  cache immediately, a "not revoked" answer is trusted for five minutes, so the check costs no
  database round trip per request.

### Map POI tiles

All four POI types share the same tile-based PostgreSQL cache:

- The map is divided into a 0.5 deg x 0.5 deg grid (roughly 55 x 40 km at European latitudes).
- Each tile is fetched once and stored for 7 days; subsequent requests for the same area are served from the database with no external API call.
- The background Worker pre-populates tiles around the car two minutes after it starts and every 6 hours after that: the OpenStreetMap layers the car has a use for (fuel, service areas, and speed cameras unless the deployment switched them off), and, for a plug-in car, charging stations when an Open Charge Map key is set.
- The `MaxOnDemandTiles` cap (1 per API request) prevents Overpass rate-limiting when many uncached tiles are requested at once; the frontend chains requests automatically with back-off when more tiles remain.

If GarageStack ever needs to run more than one Api/Worker instance, revisit this: per-vehicle
in-memory state (this cache, the revocation cache, `VehicleCommandGate`,
`NotificationCooldownGate`, the shared `UpstreamRateGate` behind the Overpass/OCM/Nominatim/Valhalla/RDW clients)
would all need to move to something shared.

## Authentication

`src/GarageStack.Api/Authentication/` wires both sign-in methods into a single session scheme, so nothing downstream has to care which one was used. Read-only API tokens sit beside it: a policy scheme (`SessionOrApiToken`, the default) hands a request carrying `Authorization: Bearer gs_...` to the token scheme and every other request to the session cookie.

- **Sessions** are ASP.NET Core cookie-auth tickets (`garagestack-auth`), encrypted with the Data Protection keys on disk. `AuthenticationSetup` answers unauthenticated API calls with 401 instead of the framework's default redirect to a login page, checks every request's session id against the `RevokedTokens` table, and keeps the principal slim: display name, subject, session id.
- **OIDC** uses the stock `AddOpenIdConnect` handler (authorization code + PKCE, `response_mode=query` so the callback carries `SameSite=Lax` cookies on plain HTTP). `OidcOptions` binds the `OIDC_*` environment variables and fails fast on a half-finished configuration; `OidcAccessPolicy` decides whether an authenticated user is also authorised, and is the piece worth reading first.
- **Password login** is the fallback. `PasswordLoginOptions.Resolve` switches it off as soon as OIDC is configured, unless `AUTH_PASSWORD_LOGIN_ENABLED` explicitly asks for both, and the API refuses to start when that leaves no way in at all.
- **The calendar feed** (`CalendarEndpoints`) is the one way in a token takes from the address rather than a header, since calendar apps send none. Its token is an `ApiToken` with `Scope = Calendar`, one per account (`ReplaceAsync`): the feed endpoint accepts only that scope from `?token=`, and the bearer scheme refuses it, so a calendar link that leaks (calendar apps sync it to their own servers) reads nothing but the feed. Request logs carry the path without the query, so the token stays out of them. `CalendarFeed` builds the events and `IcsCalendar` in Core writes the iCalendar document; climate runs are listed in UTC for the next two weeks rather than as a recurrence, so no time zone definitions are needed.
- **API tokens** (`ApiTokenAuthentication`) are looked up by their SHA-256 hash in `ApiTokens`; only the hash and the first characters are stored. A token signs in as the account that made it, through the same `garagestack:account` claim a session carries, so settings and per-account data read the same. `ReadOnlyMiddleware`, straight after authentication, is what holds a token to reading: it refuses anything but `GET`/`HEAD` (save a `POST` to the MCP server, see [The MCP server](#the-mcp-server)), the token endpoints, the full export, the logs and the diagnostics. A token has no session, so the SignalR hub (whose negotiate step is a `POST`) is not open to it.

Both `/api/auth/oidc/login` and the callback answer failures with a redirect to `/login?error=...` rather than an exception: they are browser navigations, and a JSON 500 is useless to the person looking at it (and, with auto-login on, loops).

The callback lives at `/api/auth/oidc/callback` rather than the handler's default `/signin-oidc` because nginx only proxies `/api/` and `/hubs/` to the API. Operator-facing documentation is in [`AUTHENTICATION.md`](AUTHENTICATION.md); `OidcSignInTests` drives the whole round-trip against a fake provider.

## Settings

A user's settings (theme, language, units, the dashboard layout, the map's layers and filters) belong to the account they sign in with and follow it to every device. The browser owns what they mean; the server only keeps them.

- **Stores.** `settingsUi`, `settingsDashboard` and `settingsMap` each hold one section. `persistSettings` in `settingsShared.ts` keeps a section in localStorage, which is what a page starts with and all there is while signed out, and hands it to `settingsSync`.
- **Sync.** `settingsSync` reads `GET /api/settings` alongside the router guard's session check, and the guard lets no protected view mount until it has been taken in (the dashboard arranges its cards on a first visit, and must not do so over a layout saved elsewhere). From then on each local write sends only the keys that differ from what the account was last known to hold (`PATCH /api/settings/{section}`). A key changed on this page wins over the account's copy; every other key takes the account's. The page reads again when it comes back into view (at most every 30 seconds) or back online, and an account with no copy of a section yet is filled from this browser's own.
- **Server.** `UserSettings` holds one row per account per section: a JSON object the server does not interpret beyond the fixed section list, key names, and a 16 KB cap. `UserSettingsRepository.MergeAsync` merges a save key by key, with a version column and a short randomised retry, so devices saving at the same moment keep each other's keys. Accounts are keyed by `SessionPrincipal.ResolveAccountKey`, a SHA-256 of the sign-in method and subject: no user name or email address is stored, and a password account and a provider account of the same name stay apart.
- **A new setting** needs no backend change: a field in its store's interface, defaults and parse function travels with the section. The parse function is what reads the account's copy too, so it must fall back on values it does not know, which an older or newer build on another device may have saved.

## Database

Code-first EF Core migrations live in `src/GarageStack.Data/Migrations/`. `Program.cs` runs `db.Database.MigrateAsync()` on Api startup in normal operation; in `DEMO_MODE` it calls `DemoSeeder.SeedAsync()` instead, which creates the in-memory schema and seeds fake data, bypassing a real Postgres server entirely.

The Data project has its own `DesignTimeDbContextFactory`, so the EF tooling never needs the Api's configuration:

```sh
dotnet tool restore
dotnet ef migrations add <Name> --project src/GarageStack.Data --startup-project src/GarageStack.Data
dotnet ef migrations has-pending-model-changes --project src/GarageStack.Data --startup-project src/GarageStack.Data
```

`dotnet tool restore` installs the `dotnet-ef` version pinned in `.config/dotnet-tools.json`, which matches the EF Core packages.

CI runs the second command, and the pending-model-changes warning is not suppressed anywhere, so a model change without a migration fails before it reaches a real database.

### Adding a telemetry field

A new value arriving from the car passes through several layers, in this order:

1. `TelemetrySnapshot` (the model) plus a migration, as above.
2. `TelemetryMapper` in the Worker, which maps the MQTT topic onto the new property.
3. The frontend's `TelemetrySnapshot` interface in `services/vehicleApi.ts`, mirrored by hand.
4. Wherever it should show up: a card in `frontend/src/cards/registry.ts`, and the demo data in
   `src/GarageStack.Data/Demo/` so the field is visible without a car.
5. Only for a counter that starts again from zero (per day, per charge, per journey): its entry in
   `TelemetryCompaction`'s resetting counters, so compaction keeps the total it reached before
   each reset.

What it does *not* need is a mention in the merge loops (`TelemetryFields`) or the repository's
"does this row carry anything" filters, or in `WidgetStatusDto`: the first two are derived from the model itself, and
the widget deliberately serves a curated subset. Charts are the same story in reverse: add the
field to `TelemetryHistoryPoint` and the daily statistics query starts reading rows that carry it;
`DailyStatsBuilder` and `DailyStat` then decide what a day makes of it.

## Frontend

**Without a connection.** The service worker precaches the app and answers every page address (everything but `/api/` and `/hubs/`) with its copy of `index.html`, so the app opens with no signal. The vehicle store writes the vehicle list, the status, the configuration and the newest trip (without its fixes) through to localStorage on every answer (`utils/lastKnownState.ts`) and starts from that copy on the next load while a session is held; `showingSavedState` stays true until the server answers this visit, and `OfflineNotice` then names the car's own time when nothing newer was saved. The auth store ends a session only when the server refuses it (a 4xx): no connection, a timeout or a 5xx keep the session held in storage, and the session check and the settings read give up after `STARTUP_REQUEST_TIMEOUT_MS`, so a phone with a signal that comes and goes still opens. Signing out forgets the copy. The service worker also keeps the API answers the pages read (`utils/savedApi.ts`: the car, statistics, trips and their routes, the trip log, charge sessions, maintenance, climate schedules, notifications; never the log viewer, exports, settings or a write) in `SAVED_API_CACHE`, network first: the server's answer whenever there is one, the saved copy only when the request fails or a proxy answers 502, 503 or 504. The copy is stamped with when it arrived (`X-GarageStack-Saved-At`), and `savedApiPlugin` lets a moving period stand in for itself: "the last 30 days" saved yesterday answers today's request, matched on the other parameters and a span within 10% (or the same start), while a fixed period such as a trip log month only answers its own address; saving a period drops the copy of the same period from an earlier visit. `apiCore` tells `useConnection` how every request went (answered, answered from the saved copy, or no answer), so the app knows when the server cannot be reached even while the browser claims a network (away from home without the VPN); it then asks `/api/auth/me` every 30 s until the server answers, and `useReconnect` reloads the open page. While the server is away, `OfflineNotice` (in every `ViewHeader`) says the page shows saved answers and since when, and everything that needs the server is hidden: `CommandButton` and the controls around it, the refresh button, editing trips and routes, maintenance and schedule changes, notification actions, the server-only settings tabs and the log viewer's menu entry. Raster map tiles are kept as well: the worker keeps those it has fetched for a page (`MAP_TILE_CACHE`, stale-while-revalidate, 150 tiles and 30 days), so a map on the raster fallback shows its streets offline. Only tiles that were on screen, as OpenStreetMap's tile policy requires; the layer asks for them over CORS (`crossOrigin`), since an opaque answer counts as megabytes of quota in Chrome and is not kept, and `tile.openstreetmap.org` is in the policy's `connect-src` because the worker fetches them itself. The vector basemap every map has shown is kept the same way (`BASEMAP_CACHE`, 400 entries and 30 days, only the style hosts), and the map renderer chunks, which the precache leaves out, are kept cache-first once a map has loaded them (`MAP_RENDERER_CACHE`), so every map draws offline. Signing out deletes the tile, basemap and API caches with the saved copy.

REST calls go through `frontend/src/services/` - `apiCore.ts` centralizes the `fetch` wrapper (cookie-based auth, shared 401 handling, the JSON request helpers), and each domain area (`vehicleApi.ts`, `maintenanceApi.ts`, `notificationsApi.ts`, `mapApi.ts`, etc.) builds on it. Real-time updates use `useSignalR.ts` as described above, not polling.

The vehicle store owns `activeVehicle`/`activeVin` (the one car this instance follows) and `effectiveVehicleType` (the user's manual override, else the drivetrain the API detected from the gateway's `hw_version` series code and the car's `BType` configuration code, in `VehicleTypeHelper`); views read those rather than indexing into the vehicle list or repeating the override logic. The TypeScript interfaces in `services/` mirror the API's DTOs by hand; the daily statistics endpoint (`/stats/daily`) returns one `DailyStat` per day in the browser's time zone, not snapshots: averages of the levels and the day's energy counter total, worked out on the server from every reading.

The API speaks metric only (km, km/h, bar, °C, litres, L/100 km), and so does the database. The
chosen units live in the UI settings store and are applied at the last moment by
`UnitFormatter` in `utils/units.ts`, reached through the `useUnits` composable: a value on screen
goes through `units.format(quantity, metricValue)` (or `measure` when the number and its unit are
styled apart), never through a hand-written `km` or `bar`. A distance or temperature typed into a form goes back
through `useMeasureField`, which returns the untouched metric value it loaded rather than a
round-tripped approximation.

The region, the clock and every unit default to automatic. `utils/region.ts` detects the region
once per page load, from the browser's time zone first (`utils/timeZoneRegions.ts`, generated by
`frontend/scripts/gen-time-zone-regions.mjs` from ICU's CLDR data) and from its languages after
that, since an `en-US` browser in the Netherlands is common and its time zone is not. The store
resolves the settings into `effectiveRegion`, `effectiveHourCycle` and `effectiveUnits`, and hands
the region and clock to `utils/format.ts`. Every date and time on screen goes through that file
(`formatDate`, `formatTime`, `formatDateTime`, `formatTimeOfDay` for a stored `HH:mm`), never
through `toLocaleString` directly: dates are written in the interface language in the region's
order (`en-NL` reads "09/10/2026"), times on the chosen clock, and numbers stay in the interface
language wherever the browser is.

Dashboard cards are described once, in `frontend/src/cards/registry.ts`: each entry carries the card's icon, whether it is visible by default for a given drivetrain, and whether the current telemetry has anything to show. The card ids, the default layout and the "does this card have data" checks are all derived from that list, so a new card is one entry plus its markup in `DashboardCardContent.vue`. The map's point-of-interest layers work the same way: `composables/poiTileLayer.ts` holds the fetch-by-tile, cache and cluster logic, and charging stations, fuel stations, service areas and speed cameras are four configurations of it.

Every map is Leaflet, and everything drawn on one (markers, clusters, routes, the heatmap) is a
Leaflet layer. On the map view, `composables/useTripLayers.ts` draws the trips and frames the map,
and the panels, trip list and legends around it are components in `components/map/`. The basemap underneath them is not: `composables/useBasemap.ts` adds a MapLibre GL
layer to Leaflet's tile pane, which renders vector tiles themed to match the app and labelled in
the interface language. MapLibre and its tile worker are loaded lazily through
`utils/maplibreLayer.ts` and never reach a page without a map; if that load fails, or the browser
has no WebGL, the same composable falls back to raster tiles, so a map view is never empty. A map
that is not what its page is about (the dashboard's, a trip's, a charge's) passes `deferred`: it
loads the renderer only once the page has loaded and the browser is idle (`whenPageIdle` in
`utils/async.ts`), so the page draws first and its map fills in after. The raster fallback names
the app's origin as each tile's referrer, since OpenStreetMap answers a tile request without one
with an "Access blocked" tile.

How a map looks (dark, light, or full colour with the **Colourful maps** setting) is decided once,
by `basemapVariant()` in `utils/basemapStyle.ts`, and applied by `useBasemap` to every map. A
vector map gets that variant's style; a raster map gets a `data-raster-basemap` attribute, which
`main.css` turns into a filter that greys the full-colour tiles toward the dark or light style.

## Tests

Backend tests (xUnit) and frontend unit tests (Vitest) cover logic in isolation. Most backend tests use EF's in-memory database, which has no indexes, transactions, concurrency tokens or bulk updates, so the tests in `GarageStack.Tests/Postgres` run the repositories against a real PostgreSQL (`PostgresDatabase`: a fresh database per test, copied from a template every migration has been applied to). They need `GARAGESTACK_TEST_POSTGRES`; CI's backend job runs a `postgres:18` service for them and fails rather than skips without it. On top of those,
`frontend/e2e/` holds Playwright smoke tests that run against the demo stack from
`docker-compose.demo.yml`, which is the production frontend image with the real nginx config.

That distinction matters: the Content-Security-Policy is served by nginx, so it does not exist in
the Vite dev server or in jsdom. A change that every other check accepts can still break the
shipped app, which is exactly what happened when the policy began covering `index.html` and
blocked FontAwesome's runtime stylesheet. The smoke tests fail on any policy violation, and they
check the handful of things that only appear in a real browser, such as icon sizing and the
rotated map marker. CI runs them in the `e2e` job; see
[CONTRIBUTING.md](../.github/CONTRIBUTING.md) for running them locally.

## Build conventions

Backend projects share `Directory.Build.props` (analyzers on, warnings are errors, `.editorconfig` style rules enforced in the build) and `Directory.Packages.props` (central package versions). `dotnet format GarageStack.slnx` applies the formatting rules; CI verifies them. The frontend is linted by oxlint and ESLint, its stylesheets by Stylelint, and formatted by Prettier, all verified in CI.

Versions are pinned once: package versions in `Directory.Packages.props` (the release workflow reads MinVer's version from there too, so the tag and the stamped assemblies cannot come from different MinVer majors), and pnpm in `frontend/package.json`'s `packageManager` field, which the Docker builds and the CI action both read. The one exception is the dev container: its Node feature takes the pnpm version as `pnpmVersion` in `.devcontainer/devcontainer.json`, so a pnpm bump changes both. Runtime defaults belong to the app rather than to the deployment files: the compose files and the all-in-one entrypoint pass a setting through only when the operator sets one, so numbers like the tyre pressure thresholds exist in exactly one place.
