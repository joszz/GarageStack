# Trip log

![The trip log: totals per purpose, a compact list of trips with their purpose, times, addresses and distance, and beside it the selected trip's details with its route on a map](../screenshots/desktop-trip-log.webp)

**Trip log** in the menu lists the saved trips of a month or a year, picked under **Filters**. Each trip has its times, the addresses it left from and arrived at, and the odometer at either end.

- **Sort trips:** [purposes](#purposes), [places](#places) and [who drove](#who-drove)
- **Correct a trip:** [edit the route](#edit-the-route), [join](#join-two-trips) or [hide](#hide-a-trip)
- **Compare drives:** [favourite routes](#favourite-routes)
- **Read a trip:** [details](#a-trips-details), [how it is measured](#how-a-trip-is-measured) and [drives nobody saw](#drives-nobody-saw)
- **Take it with you:** [export](#export)

A trip appears once the car has been parked for a few minutes.

> [!NOTE]
> The log is as complete as what the car reported. Check it before you rely on it, above all trips without a route and any you hid or joined.

## Purposes

Mark a trip as **business**, **commute** or **private**. Choose the same one again to clear it. When trips in the period have no purpose yet, one button gives them all the same one.

The distance per purpose is at the top (on a phone, under **Show the distance per purpose**). Click **All trips** for the driving time, the average and longest trip and the average speed, and on a hybrid the fuel used.

The search box finds trips by route, notes or place.

## Places

Save the places you go to, and trips get their purpose by themselves. Set them under **Settings > Vehicle > Places**, with the **Places** button at the top of the log, or by clicking a trip's address.

| Place | How many | Trips it labels |
| --- | --- | --- |
| Home | One | Between home and work: commute |
| Work | Several | Between home and work: commute |
| Other, such as a relative's house | Up to 30 places in all | A trip that ends there gets the purpose you gave the place, and so does the way back from there to home or work |

- A trip that ends at no saved place stays without a purpose.
- A label set this way shows **Automatic**. Trips you marked, or deliberately left unmarked, are never changed.
- A trip counts as being at a place within its radius: 250 m, unless you change it. Where places overlap, the nearest one counts.
- Adding, moving or removing a place also updates the automatic labels of trips already in the log.

A place can also notify you, each switched on per place:

- **Notify on arrival and departure**, when the car parks there or drives away.
- **Remind me to plug in**, when a plug-in car is left there without the charger connected, below the charge level you choose (10 to 100 %).

See [Notifications](NOTIFICATIONS.md) for when these are sent.

## Who drove

Name the drivers under **Settings > Vehicle > Drivers**, with the phones they carry. That needs [Phone GPS](../PHONE_GPS.md), from the app or from Dawarich.

- A trip that one driver's phone travelled in shows that they drove it.
- With two drivers' phones on board, the trip shows a question mark, and its details ask who drove.
- Choose a driver in the details to set it yourself, and the same one again to leave it to the phones. What you chose stays when drivers change later.
- **Filters** can list one driver's trips, or those nobody is known to have driven.

## Favourite routes

Do you drive the same way often, such as home to work? Choose **Save as route** in a trip's details, and every trip between the same two ends counts as a run of it.

- **What you see**: how long it usually takes, the fastest and slowest run, the distance and the consumption. "Usually" is the middle run, so one drive stuck in a jam does not move it.
- **Settings**: how far from either end a trip may start or stop, and whether the way back counts too.
- **Under Filters**, the log and the map can show one route's runs only.
- **Notify when finished** sends a notification after each run, with how long it took against the usual.
- **On the dashboard**, the [Favourite route card](DASHBOARD.md#driving) says whether the range left covers the one you drive most.

## Correct a trip

### Edit the route

For a trip that starts some way down the road, or cuts through places you never drove. Press the pen on the route in the trip's details, or **Edit route** under a selected trip on the map.

- Move the start or end by tapping the map or dragging the marker, or put it where the car was parked before or after with one tap.
- Add or remove points in between. Yours are drawn dashed; the car's own are never moved.
- Every step can be undone, and **Reset to recorded** goes back to what the car reported.

Saving updates the map, the addresses and the speeds. The distance stays the odometer's.

### Join two trips

A short stop, such as filling up, splits one drive in two. **Join with next trip** (tap twice) makes them one and keeps both notes. A purpose you chose is kept; otherwise the joined trip is labelled again, so home to the fuel station to work becomes a commute.

**Undo join** (tap twice) puts both back as they were before. Changes made to the joined trip since are lost. Several joins are undone one at a time, the last first.

### Hide a trip

A trip that should not count can be hidden. It leaves the map, the statistics, the dashboard, the totals and the export, but is not deleted. Switch on the hidden trips under **Filters** to find it, and **Show again** brings it back.

## A trip's details

On a computer they stand beside the list; on a phone or tablet they open in a dialog.

- **Notes**, for anything worth recording. They save when you leave the field.
- **New on this trip**: a town the car had never been in, areas new to its map, or a badge, when there are any. See [My world](MY_WORLD.md).
- **Star** a trip to find it again under **Filters**, and to keep it as a stamp in [My world's album](MY_WORLD.md#album).
- **Speed and height** along the way. GPS height is rough, a few metres either way, and a car that reports none has no height profile.
- **Fuel and consumption**, on a plain hybrid, from the car's own trip computer. A trip under 1 km shows no consumption. Other cars count energy rather than fuel there, so they show neither.
- **GPX** saves the route for a route planner, a sports app or geotagging photos.

## How a trip is measured

- **Distance** is the odometer's when the car reported it at both ends. Otherwise it is measured along the GPS points, which comes out a little short.
- **Addresses** are looked up once and then kept with the trip for good. With [place names](MAP.md#place-names) off, trips show coordinates and nothing is looked up.

### Drives nobody saw

A sleeping car is asked for news about once a day, so a drive can pass without a single position. When the car is next seen elsewhere, with the odometer up by about that far, the trip is still saved. It is marked with a crossed-out eye, and drawn as a dashed straight line with the odometer's distance.

The mark goes once you join it with a trip the car did report, or a phone's positions fill it in. See also [A trip is missing](../TROUBLESHOOTING.md#a-trip-is-missing).

## Export

**Settings > Data & API > Trip log** saves a month or a year as a spreadsheet, in the columns of a Dutch *rittenregistratie*:

- date, departure and arrival time, from and to address;
- odometer at the start and end, and the distance;
- purpose and notes;
- the fuel used on a hybrid, and the driver on a car with drivers.

Hidden trips are left out. The file uses your distance unit and clock, and opens in columns in Excel: comma-separated with the app in English, semicolon-separated with decimal commas in the other languages. Exporting a whole year can take a while the first time, as missing addresses are looked up first.
