# Charging and statistics

- [Charge history](#charge-history)
- [Statistics](#statistics)
- [Year in review](#year-in-review)

## Charge history

![The charge history: a list of AC and DC sessions with their charge levels, peak power and energy, the newest one opened on its charging power curve](../screenshots/desktop-charge-history.webp)

**Charge history** in the menu lists every charge, the ongoing one included: how long it took, the battery level before and after, the odometer and the peak power. Pick the period under **Filters**: the last 90 days to begin with, up to a year.

Open a charge for its power curve, where it was, and the distance and energy since the charge before.

- **The kWh are the car's own**: the change in its battery reading, not what the charger delivered. They are as good as the [battery size](../INSTALLATION.md#check-your-battery-size) they are counted on.
- **On a plug-in hybrid** they show once `HV_BATTERY_CAPACITY_KWH` is set, because MG counts them on a battery of another size. Consumption since the last charge shows on a full electric car only.
- **A charge no reading caught**, such as one on a timer while the car slept, is marked with a crossed-out eye. It is rebuilt from the start and end times the car reported afterwards, so its power is not known. See [A charge is missing](../TROUBLESHOOTING.md#a-charge-is-missing).

A plain hybrid never charges from a plug, so it has no charge history.

## Statistics

![The statistics: insight cards for the month's distance, average trip length, energy used, efficiency, remote preconditioning, peak drive time, 12V trend, parking spots and average speed, above charts of the EV battery and the tyre pressures](../screenshots/desktop-statistics.webp)

Pick the period under **Filters**: the last 7, 30 or 90 days, this or last month, this or last year, or dates of your own. Charts show a point per day up to about three months, per week up to a year, and per month beyond that. A period longer than a month also gets a table per month.

The cards can be dragged into another order, and switched off one by one.

### The insight cards

| Insight | What it says |
| --- | --- |
| Distance in period | The distance by the car's own day counter, or by the odometer where it has none |
| Energy used, or Fuel used | What the car's own counter says it used. Energy lost while parked counts too. A fully electric car without that counter gets it from [the battery level](DASHBOARD.md#what-the-car-does-not-count), shown with ≈ when some of the driving is missing from it |
| Efficiency, or Consumption | What it used per distance, over the same days |
| Avg trip length | The average distance per trip |
| Avg speed | The average speed while moving, stops left out |
| Peak drive time | The hour most trips start in |
| Places visited | How many different [places the car went to](#places-visited) |
| Remote preconditioning | How much of the readings had remote climate on |
| 12V trend | How far the 12V battery's resting voltage moved: the last week against the first |
| Electric share today | The estimated share of today's driving on electric power (PHEV) |
| Range on a full battery | How far a full battery would go the way the car was driven (BEV). It needs at least three usable pairs of charges |
| Distance per charge | The distance usually driven between charges: the middle value, so one missed charge does not pull it up. On a PHEV this includes driving on petrol |
| Typical charge | The average battery level charges started from and ended at |

### Two charts worth knowing

- **Consumption by outside temperature** shows how much more the car uses in winter: L/100 km on a plain hybrid, kWh/100 km on a plug-in car, in steps of five degrees. A bar needs at least 5 km of driving, so a longer period fills more of them. An MG4 EV Urban often sends 0 °C while parked without having measured it; that is left out here and for the climate schedules, unless the reading before it was below 10 °C.
- **12V battery** shows the lowest voltage of each day with the engine off, against the warning level. While driving, the car holds it near 14 V, which says nothing about the battery.

### Places visited

![The places visited dialog: every place the car went to as a circle on a map, wider for more visits, above a list with the most visited place first, when the car was last there and how long it usually stays](../screenshots/desktop-visited-places.webp)

Click the card to see where the car goes: each place on the map and in a list, the most visited first, with when the car was last there and how long it usually stays. It starts with the page's period; **All trips** goes back to the first trip. The search box finds a place by its name or address.

Click a place for every visit to it, and a visit to open that trip in the [trip log](TRIP_LOG.md). **Save as place** makes the spot one of your [places](TRIP_LOG.md#places), so its trips get a purpose by themselves and it can notify you.

- Stops within about 150 m of each other are one place. A saved place takes every stop within its own radius.
- The usual stay is the middle one, so one long stay does not pull it up. A stay only counts when the car was seen both coming and going.
- Moving the car on the spot (less than 1 km, back to the same place) does not end a visit. A [hidden trip](TRIP_LOG.md#hide-a-trip) is no visit itself, but does end the one before it.

## Year in review

![The year in review: the year's distance, trips, driving time and days driven, its longest trip, busiest month, favourite day and most days in a row, above the distance per month as bars and the days the car was on the road](../screenshots/desktop-year-review.webp)

A button at the top of Statistics sums up a calendar year from the trip log:

- the distance (the odometer's, as in the trip log), trips, driving time and days driven;
- the longest trip, the busiest month, the favourite day and the most days in a row;
- the distance per month, and every day of the year as a heatmap;
- the five places the car went most;
- what it used per distance in each season, on a car that counts energy or fuel. South of the equator, going by where most of the year's trips ended, December starts summer.

Hidden trips are left out. In January it opens on the year just ended. **Share as picture** turns it into an image to share or save. The image is made in your browser, and nothing is uploaded.
