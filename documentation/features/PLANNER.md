# Planner

![The planner: across the top the next seven days with the forecast, the climate runs and a reminder on their days, under it Coming up listing the overdue service first, and below those the climate schedules, with a Skip button for the next run, and the maintenance items](../screenshots/desktop-planner.webp)

**Planner** in the menu holds what is ahead for the car:

- [The next seven days](#the-next-seven-days)
- [Climate schedules](#climate-schedules)
- [Maintenance](#maintenance)
- [Reminders](#reminders)
- [Dutch registration (RDW)](#dutch-registration-rdw)
- [Calendar feed](#calendar-feed)

**Coming up** lists it all, soonest first: the next climate runs, maintenance coming due, your own reminders, and the APK of a car with a Dutch plate. Overdue items come first. A service due by distance shows the day it is expected, at the pace you drive, and comes last while that cannot be told. Choose one to open it.

## The next seven days

A strip across the top with a column per day: the climate runs at their time, and the services, reminders and the APK that come due. Choose one to open it. On a phone the strip scrolls sideways. It is there when one of the seven days has something in it.

With the [weather forecast](../CONFIGURATION.md#weather-forecast) switched on, each day also shows its coldest and warmest hour where the car last was, and the chance of rain. A snowflake marks a day that gets down to freezing. The strip then always shows.

A schedule before you usually leave shows its next run only, as the ones after it follow your routine.

## Climate schedules

Have the car warm, or cool, when you leave. Schedules run on the server, so no phone or browser has to be open.

### When it starts

| Choice | How it works |
| --- | --- |
| **Weekdays** | At a set time on the days you choose |
| **Once** | Choose no weekday, and it runs the next time that time comes round |
| **Before I usually leave** | 5 to 60 minutes before the car usually leaves a saved place, such as home |

A set time stays the same across daylight saving time.

**Before I usually leave** learns from the trips of the last eight weeks. A weekday counts once the car has left the place at about the same time at least three times, on at least half of those weekdays. The form shows what it found ("Usually leaves Home: Weekdays 07:40"). It runs only while the car is parked there, and follows your routine as it changes. Removing the [place](TRIP_LOG.md#places) switches the schedule off.

### What it does

- A temperature (16 to 28 °C), the fan only, or the front defrost.
- Seat heating for either front seat, where the car takes that remotely, and the rear defroster.
- For 10 to 40 minutes, as in [Keeping climate on longer](REMOTE_CONTROL.md#keeping-climate-on-longer).

### Skipping mild days

A schedule can run only below or above an outside temperature. The car's own reading from the last three hours decides. Without one, the [weather forecast](../CONFIGURATION.md#weather-forecast) does, if you switched that on. Without either, the schedule runs.

### Skipping one run

For a day the car stays home, without switching the schedule off:

- **From the notification.** 15 minutes before a run, a notification says climate is about to start. **Skip this time** leaves that run out. It is not sent when the run would not go ahead anyway, on a mild day for example.
- **In the planner.** **Skip** beside a schedule leaves out its next run, today's or a later one. **Undo** brings it back, as long as its time has not passed.

The schedule goes on with its next day. One that runs once switches off. Changing when a schedule starts, or switching it off and on, ends the skip.

Too late to skip? The notification that climate is on has a **Switch off** button.

### When it does not run

- While the car is being driven.
- When a schedule before you usually leave finds the car somewhere else.
- When it is more than 10 minutes late, after a restart of the server for example. The run is then recorded as missed.

A car that answers it is busy, or asks to try again later, is asked up to three times, so climate can start a few minutes late.

Each run also sends a notification of how it went: started, refused, or no answer. The planner shows when each schedule runs next, and marks one whose last run went wrong. Open the schedule to see how that run went.

The switch beside a schedule turns it on or off without opening it.

## Maintenance

Keep the car's service items, such as the oil, the tyres or the yearly inspection.

- **Intervals.** By distance, by time, or both: then it is due at whichever comes first.
- **Suggestions.** The form for a new item names common services to choose from, and so does the panel while a car has fewer than three items. How often each is due is for you to fill in: the car's service booklet says.
- **Status.** *OK*, *due soon* once 90 % of the interval has passed, *overdue*, or *not tracked yet* while you have logged no service.
- **Logging a service.** The date, the odometer (filled in for you), the cost and notes. The interval starts again from there, and the history is kept.
- **Expected date.** For an item due by distance, around when that will be, from how much the car was driven over the last 90 days. It needs two weeks of readings, and the calendar feed leaves it out, as it moves with every trip.
- **Progress.** A bar shows how much of the interval has passed, by distance or by time, whichever is further along.
- **Costs.** Under the items is what was spent this year, last year and in total. Amounts show in the currency under **Settings > General**; changing that does not convert them.
- **Reminders.** A [notification](NOTIFICATIONS.md#maintenance-and-registration) when an item becomes due soon or overdue. The most urgent item is also on the dashboard, in the [Homepage widget](../WIDGET.md) and in [Home Assistant](../HOME_ASSISTANT.md#garagestacks-own-sensors).

## Reminders

For anything else with a date: renewing the insurance, putting the winter tyres on. A reminder has a name, a date and a note, and can repeat every so many months.

- **A notification** comes a week ahead and on the day, from 08:00 in the server's time zone (`TZ`). After that it comes once a week until the reminder is done.
- **Mark as done** removes a reminder. One that repeats moves on to its next date, counted from the date it was for, so doing it late does not shift the rest.

Use [maintenance](#maintenance) for what depends on the distance driven, or for what you want to keep the history and costs of.

## Dutch registration (RDW)

For a car with a Dutch licence plate: when the APK runs out, its open recalls and whether it is insured, from the [RDW's open data](https://opendata.rdw.nl).

1. Set `RDW_ENABLED=true`. Until then nothing is sent, and none of this shows.
2. Enter the plate under **Settings > Vehicle > Licence plate**, with or without dashes. It is looked up at once, and then once a day.

The planner's **Registration** panel shows all three. On the dashboard, the **APK & recalls** card shows the days left and the number of open recalls. Open either for the APK date, the insurance, each recall with what can happen and what the dealer does about it, and those already repaired.

The RDW writes its recall texts in Dutch only. With the interface in another language:

- **Chrome or Edge on a computer** translates them itself, on your device. The first time it asks for a click on **Translate the texts**, to fetch the language. **Show the Dutch texts** brings back the originals. This needs GarageStack over HTTPS.
- **Any other browser** gets a **Translate with Google** link with each open recall. The text is sent to Google when you follow it, without your plate or anything else about the car.

The plate is the only thing sent, with the RDW's own codes for its recalls. **Remove** clears it, along with what the RDW said. The other settings are in [`CONFIGURATION.md`](../CONFIGURATION.md#dutch-registration-rdw), and the notifications under [Maintenance and registration](NOTIFICATIONS.md#maintenance-and-registration).

## Calendar feed

See these dates in Google Calendar, Apple Calendar, Outlook or any other calendar app:

- the APK expiry date;
- the due date of each maintenance item that has an interval in months;
- your reminders;
- the climate runs of the next two weeks (for a schedule before you usually leave, only the next one).

**To subscribe**, go to **Settings > Data & API > Calendar feed** and choose **Make a calendar link**. **Add to calendar** opens it on the device you are on. Elsewhere, paste the link where the app adds a calendar from a URL (Google Calendar: *Other calendars > From URL*).

- **Changes take a while to show.** The calendar app decides how often it looks, and Google Calendar can take up to a day.
- **The events are in the language** the app was in when you made the link.
- **Keep the link to yourself.** Anyone who has it can read these dates, though nothing else, and calendar apps keep it on their own servers. It is shown once. **New link** replaces it, and **Stop** ends it.
- **Behind a sign-in proxy**, let the feed through: see [Behind a sign-in proxy](../HTTPS.md#behind-a-sign-in-proxy).
