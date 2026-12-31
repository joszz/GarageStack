# GarageStack

**A self-hosted dashboard, trip log, charge history and map for your MG.**

[![Latest release](https://img.shields.io/github/v/release/joszz/GarageStack)](https://github.com/joszz/GarageStack/releases/latest)
[![Docker image build](https://github.com/joszz/GarageStack/actions/workflows/docker-publish.yml/badge.svg?branch=main)](https://github.com/joszz/GarageStack/actions/workflows/docker-publish.yml)
[![MIT licence](https://img.shields.io/github/license/joszz/GarageStack)](LICENSE)
[![Website](https://img.shields.io/badge/website-joszz.github.io%2FGarageStack-3b82f6)](https://joszz.github.io/GarageStack/)

<picture>
  <source media="(prefers-reduced-motion: reduce)" srcset="documentation/screenshots/desktop-dashboard.webp">
  <img src="documentation/screenshots/desktop-dashboard-driving.webp" alt="The GarageStack dashboard while the car drives: its speed and the road under it moving, its tyre pressures, temperatures and charge, the car following the road on the map, and cards for the battery, range, doors, windows, climate and today's driving" width="1280">
</picture>

**[Quick start](#quick-start)** · **[Features](#features)** · **[Screenshots](documentation/screenshots/README.md)** · **[Documentation](documentation/README.md)** · **[Website](https://joszz.github.io/GarageStack/)**

GarageStack is a free, open-source web app for **modern MG cars**, the ones built by SAIC Motor such as the MG4, MG5, ZS EV and HS PHEV. It signs in to the same service the official MG iSmart app uses, and turns what your car reports into a live dashboard, a log of every trip, and a warning when something is off. It works for hybrids, plug-in hybrids and full electric cars.

Everything runs in Docker on your own hardware. There is no subscription, and no account beyond your MG login.

> [!NOTE]
> If your car does not use the MG iSmart app, GarageStack will not work with it. That includes the classic British-built MGs, such as the MGB, Midget and MGF.

## Features

Each links to a guide with the details.

**Your car**

- **[Dashboard](documentation/features/DASHBOARD.md)**: battery, fuel, tyres, doors, windows and climate at a glance on a drawing of your MG that shows what stands open, directions to where it is parked, and a link that lets someone follow your drive live.
- **[Remote control](documentation/features/REMOTE_CONTROL.md)**: climate, locks, boot and charging, with an answer on whether the car did it. It can also lock the car when you walk away and forget.
- **[Notifications](documentation/features/NOTIFICATIONS.md)**: a soft tyre, a car left unlocked, rain on its way to an open window, too little charge for tomorrow, and more.

**Your drives**

- **[Map](documentation/features/MAP.md)**: every trip along the roads you took, with a heatmap, speed limits, and layers for charging and fuel stations.
- **[Trip log](documentation/features/TRIP_LOG.md)**: business, commute or private, who drove, corrections, and an export to a spreadsheet.
- **[Charging and statistics](documentation/features/CHARGING_AND_STATISTICS.md)**: every charge with its power curve, consumption over the years, and a year in review.

**Planning ahead**

- **[Planner](documentation/features/PLANNER.md)**: climate schedules that have the car warm when you leave, maintenance that says when it is due, reminders of your own, and the APK and recalls of a car with a Dutch plate.

**Around it**

- **[An app on every device](documentation/features/APP_AND_SETTINGS.md)**: installable, works without a connection, in six languages and your own units.
- **Your homelab**: [Home Assistant](documentation/HOME_ASSISTANT.md), [webhooks](documentation/WEBHOOKS.md), a [Homepage widget](documentation/WIDGET.md), [single sign-on](documentation/AUTHENTICATION.md), a [read-only API](documentation/API.md) and [AI assistants](documentation/MCP.md).

## Screenshots

Every trip on one map, listed by where it went, over a heatmap of the roads you drive most:

![The map: a month of trips listed by where they went, drawn along the roads between Amsterdam, Haarlem, Almere, Utrecht, Amersfoort, The Hague and Delft over a heatmap of the most driven roads](documentation/screenshots/desktop-map.webp)

And on a phone:

<!-- markdownlint-disable MD033 -->

| Dashboard | Map | A single trip |
| --------- | --- | ------------- |
| <img src="documentation/screenshots/mobile-dashboard.webp" alt="The dashboard on a phone" width="240"> | <img src="documentation/screenshots/mobile-map.webp" alt="The map on a phone" width="240"> | <img src="documentation/screenshots/mobile-map-trip.webp" alt="One trip from Amsterdam to The Hague on a phone, green where it kept to the speed limit and red where it went over" width="240"> |

<!-- markdownlint-enable MD033 -->

The [gallery](documentation/screenshots/README.md) has every page, on a desktop and on a phone.

## Quick start

> [!IMPORTANT]
> **GarageStack and the MG app cannot use the same account at the same time.** Give GarageStack the car's owner account, and sign in to the MG app with a secondary one. [How to set that up](documentation/INSTALLATION.md#mg-ismart-account-and-session-limits) takes a few minutes, and is best done first.

You need Docker on a 64-bit machine, a Raspberry Pi 4 or 5 included. Fill in your MG account and the address you will open in your browser:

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

Open that address and sign in with your MG account. The first data can take a few minutes, or until a sleeping car wakes up.

- **Once the car has appeared:** [check its battery size](documentation/INSTALLATION.md#check-your-battery-size). Every kWh figure is counted on it, and the car does not say what it is.
- **Docker Compose, Unraid, or a login of its own:** see [Installing GarageStack](documentation/INSTALLATION.md).
- **On your phone, with push notifications:** that needs [HTTPS](documentation/HTTPS.md).
- **No data?** See [Troubleshooting](documentation/TROUBLESHOOTING.md).
- **Just looking around?** [Demo mode](documentation/DEMO.md) runs it on sample data, without a car or an MG account.

<a id="backup-and-restore"></a>

## Documentation

| I want to... | Read |
| --- | --- |
| install it | [Installing GarageStack](documentation/INSTALLATION.md) |
| change a setting | [Configuration](documentation/CONFIGURATION.md) |
| update it, monitor it or back it up | [Updating, monitoring and backups](documentation/UPDATING_AND_BACKUP.md) |
| know what leaves my network | [Privacy and security](documentation/PRIVACY_AND_SECURITY.md) |
| fix a problem | [Troubleshooting](documentation/TROUBLESHOOTING.md) |
| see everything there is | [All documentation](documentation/README.md) |

What changed in each version is on the [releases page](https://github.com/joszz/GarageStack/releases).

## Contributing

Bug reports, ideas and pull requests are welcome. [`CONTRIBUTING.md`](.github/CONTRIBUTING.md) says how to start, and you do not need a car for it. Found a vulnerability? See [`SECURITY.md`](.github/SECURITY.md).

---

> **Development note:** This project was built with AI-assisted development (Claude Code). All code was reviewed, directed, and validated by a human developer throughout - AI acted as a coding assistant, not an autonomous agent.
