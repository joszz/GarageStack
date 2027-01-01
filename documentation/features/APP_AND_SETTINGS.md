# The app and its settings

- [Install it as an app](#install-it-as-an-app)
- [Without a connection](#without-a-connection)
- [Language, region and units](#language-region-and-units)
- [Vibration](#vibration)
- [Settings follow you](#settings-follow-you)
- [Your data](#your-data)
- [Logs](#logs)

## Install it as an app

GarageStack is a web app you can install on a phone or computer, with an icon on the home screen and push notifications. Where the browser allows it, GarageStack offers to install itself; you can turn that offer down for good. On other browsers, use the browser's **Install app** or **Add to Home Screen**.

Installing and push both need [HTTPS](../HTTPS.md).

## Without a connection

The installed app also opens without a connection, in an underground car park for example, or away from home without your VPN.

- **Every page shows what this device last loaded**, and says from when.
- **Buttons that need the server are hidden** until it can be reached again.
- **The map keeps the areas you looked at**, for a month. It never downloads areas you have not looked at, which OpenStreetMap's tile policy forbids.
- **Directions to the car** still offers the coordinates, and a link for a map app with offline maps.

Signing out removes the saved pages and maps from the device.

## Language, region and units

**Language.** English, Dutch, Spanish, French, Brazilian Portuguese and European Portuguese. The app follows the browser until you pick one under Settings. Notifications have [a language of their own](NOTIFICATIONS.md#language).

**Region and units**, also under **Settings > General**, follow the region your browser is in, taken from its time zone. Each can be set by hand:

| Setting | Choices |
| --- | --- |
| Distance | Kilometres or miles |
| Temperature | Celsius or Fahrenheit |
| Tyre pressure | bar, psi or kPa |
| Fuel consumption | L/100 km, or miles per UK or US gallon |
| Clock | 24-hour or 12-hour |
| Currency | What maintenance costs show in |
| Region | The date order, and the default for the rest |

Everything is stored in metric and converted only for display, so switching back and forth loses nothing. The Homepage widget, Home Assistant and the settings in [`CONFIGURATION.md`](../CONFIGURATION.md) stay metric.

## Themes

Under **Settings > General > Theme**: Light, Dark, or **System**, which follows each device's own light or dark setting. Below them are the colour themes, each shown as a page in its colours; a tap puts one on the page at once. The maps follow the light or dark theme a colour theme builds on.

**New Year** comes with a night sky and fireworks behind the page. In December the menu counts down to the new year, the last ten seconds are spelled in the sky, and at midnight the fireworks come to the front, on your device's own clock. The button in the menu sets them off at any time; they never block a tap. **Fireworks and moving stars** under the themes makes the sky stand still. That switch starts off on a device that asks for less motion (Windows: Animation effects), and is kept per device.

### A theme of your own

A theme is one JSON file of colours. [Adding a theme](../../.github/CONTRIBUTING.md#adding-a-theme) shows what goes in it, and the [style guide](../STYLE_GUIDE.md#themes) what each colour is for. To use one on your own installation, put the file in its themes folder and open Settings again; there is nothing to build or restart afterwards.

| Installation | Folder |
| --- | --- |
| All-in-one, Unraid | `themes` inside the folder you mounted at `/data` |
| Docker Compose | `themes` beside `docker-compose.yml`. Take the `#` away in front of the two `volumes` lines under `frontend` once, and run `docker compose up -d` |

- Everyone who can open the sign-in page can read these files, so put nothing else in the folder.
- A theme does not show up? The browser's console (F12) says what is wrong with its file.
- It has the same `id` as one that comes with GarageStack? Then that one is shown. Give yours another.

Made one others would like? It makes a good first pull request.

## Vibration

On an Android phone or tablet, GarageStack vibrates briefly when there is something to notice:

- **The car answered a command**: two short pulses when it was carried out, one long one when the car refused or never answered. An answer can take half a minute, so you need not keep looking. Stay on the page you sent it from, with the screen on.
- **A button asks for a second tap**, as unlocking does: nothing has happened yet.
- **Switches, sliders and moving cards**: a light tick for each step.

**Settings > General > This device > Vibration** sets it to Off, Light, Medium or Strong, and plays the one you pick. A browser can only make a vibration longer, not harder, so that is how the levels differ. It is kept per device.

**Nothing vibrates?** The browser drops these vibrations while the phone is on silent or on do not disturb, and GarageStack cannot tell that it did. Vibrate mode is fine. The buzz of a long press on a card is the browser's own: it comes through do not disturb, and stays when the setting is Off.

The setting only shows where it works, such as in Chrome, Edge and Samsung Internet on Android. Browsers on an iPhone or iPad cannot vibrate.

## Settings follow you

Theme, language, units, the dashboard's layout and the map's layers are saved to your account, so every device you sign in on looks the same. Notification choices are the exception: those are [per device](NOTIFICATIONS.md#choosing-what-you-get), as is everything under **Settings > General > This device**.

Settings has the tabs General, Vehicle, Map, Phone GPS, Notifications and Data & API. A tab with nothing to set for your car or installation is left out.

## Your data

All under **Settings > Data & API**:

| Download | What is in it |
| --- | --- |
| **Your data** | Everything GarageStack keeps, as one zip: per car its trips, drivers, maintenance, schedules, places, tyres and every reading (as CSV), and your notifications and settings |
| **Trip log** | A month or a year of trips as a spreadsheet, see [Export](TRIP_LOG.md#export) |
| **Diagnostics** | A small zip to attach to a bug report, see [Asking for help](../TROUBLESHOOTING.md#asking-for-help) |

The diagnostics hold the version, which parts are on and healthy, the car's type and configuration codes, and a week of readings and warnings. VINs become car-1 and car-2. Plates, positions, email and IP addresses, web addresses, host names, sign-in names and the names of API tokens are taken out. Each reading says only whether it came with a position, which shows why a trip is drawn as a straight line.

The same page makes [API tokens](../API.md#read-only-api-tokens) and the [calendar feed](PLANNER.md#calendar-feed).

## Logs

The **Logs** page shows what the API and the Worker logged, newest first, filtered by service, level and text. A live mode adds what was written every ten seconds. The files stay on the server, one per day, and `LOG_RETAINED_FILES` sets how many are kept.
