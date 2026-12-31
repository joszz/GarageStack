# Dashboard

![The dashboard: the car on the road with its speed, tyre pressures, temperatures and charge, a map of where it is, and cards for the battery, range, doors, windows, climate and today's driving](../screenshots/desktop-dashboard.webp)

The car's latest state, live. It shows the cards that fit your car: hybrid (HEV), plug-in hybrid (PHEV) or full electric (BEV).

- [Making it yours](#making-it-yours)
- [The cards](#the-cards)
- [Tyre history](#tyre-history)
- [Temperature history](#temperature-history)
- [When the data is old](#when-the-data-is-old)
- [Directions to the car](#directions-to-the-car)
- [Live drive link](#live-drive-link)

## Making it yours

- **Cards.** The dashboard's edit mode reorders the cards and switches each one on or off.
- **The car itself.** The app's own car, or an MG4, MG5, HS, ZS EV or Cyberster, under **Settings > Vehicle > Car model**. The map draws the same one. It has a sunroof if the car reports one, or if **Sunroof** is switched on there. The Cyberster is drawn with its roof down, so it shows none. With more than one car on the account, each keeps its own model and colour.
- **Open parts.** An open door, bonnet, boot or sunroof is drawn open on the dashboard's car, and an open window glows amber. If the chosen model has no such part (the Cyberster has no rear doors), a badge shows it instead.
- **Temperatures.** Beside the drawn car: inside on the left, outside on the right, in whole degrees. A snowflake marks 2 °C or colder outside. A temperature the car does not report is left out. A dash outside means the parked car sent a 0 it had not measured, as an MG4 EV Urban often does: one is only believed when the reading before it was below 10 °C. Tap either one for its [history](#temperature-history). **Settings > General > Temperatures on the overview** switches them off.
- **The car's colour.** A preset, or two colours of your own, under **Settings > Vehicle > Car colour**. The map draws the car in it too.
- **The car's type.** Set it by hand under **Settings > Vehicle > Vehicle type** when detection gets it wrong.

## The cards

"All" means every car. Cards marked *off by default* are switched on in edit mode.

### Battery, fuel and charging

| Card | Shows | Cars |
| --- | --- | --- |
| Fuel Level | How full the tank is | HEV, PHEV |
| Fuel Range | The remaining range on fuel | HEV, PHEV |
| EV Battery | State of charge | PHEV, BEV |
| Electric Range | How far the car expects to drive on the battery alone | PHEV, BEV |
| HV Battery | State of charge, voltage, current and power, and the [battery size](../INSTALLATION.md#check-your-battery-size) the kWh are counted on: on a BEV always, on another car once it is set. On a plug-in car also the charge current limit and the charge target, both settable | All |
| Charging | Whether the car is charging | PHEV, BEV |
| Charge Time | Estimated minutes to the charge limit | PHEV, BEV |
| Charging Session | Charging power, cable lock, charging type, last start and end. Start or stop charging, lock or unlock the cable, set the schedule | PHEV, BEV |
| Battery Heating | Status and schedule. Switch it on or off, set the schedule | PHEV, BEV |
| Distance Since Charge | See [below](#distance-since-the-last-charge) | PHEV, BEV |
| Efficiency Since Charge | Energy used per distance since the last charge | PHEV, BEV |
| 12V Battery | Voltage, amber once it has stayed below the warning level for five minutes and red once it has stayed 0.3 V or more below it. Opens the last month of where the battery rested each day parked | All |

### Driving

| Card | Shows | Cars |
| --- | --- | --- |
| Odometer | Total distance driven | All |
| Daily Distance | Distance driven today, by the car's own counter. An MG4 starts it, and the energy, again at every charge; the statistics add the whole day up. A car without that counter gets it [worked out](#what-the-car-does-not-count) | All |
| Daily Energy | Energy used today in kWh, or fuel in litres on an HEV. On a PHEV once `HV_BATTERY_CAPACITY_KWH` is set | All |
| Efficiency Today | Today's energy consumption in your unit, or fuel consumption on an HEV | All |
| Active Trip | Distance of the trip being driven, or of the last one while parked | All |
| Top Speed | Highest speed of the last completed trip | All |
| Speed | Current speed | All, off by default |
| Favourite route | The [route](TRIP_LOG.md#favourite-routes) you drive most: how long it usually takes, how far it is, and whether the range left covers it | All, off by default |

### Doors, windows and climate

| Card | Shows | Cars |
| --- | --- | --- |
| Doors | Lock and door states. Lock, unlock and open the boot, or open and close a power tailgate (switched on under **Settings > Vehicle**) | All |
| Windows | Window and sunroof states | All |
| Sunroof | Open or closed, for a car that has one (**Sunroof** under **Settings > Vehicle**) | All, off by default |
| Climate | Temperature, seat heating, steering wheel heating, defroster | All |
| Next climate start | When a schedule starts climate next | All, off by default |
| Lights | Main beam, low beam, sidelights | All |
| Find My Car | Sounds the horn and flashes the lights | All |

### Upkeep

| Card | Shows | Cars |
| --- | --- | --- |
| Maintenance | The most urgent of your maintenance items | All |
| APK & recalls | The APK date and days left, open recalls, and the insurance on record | All, with `RDW_ENABLED` and a plate set |

### What the car does not count

Not every car counts what it drove and used today and since the last charge: an MG4 EV Urban counts none of it. GarageStack then works the figures out, and shows them with ≈. A car that does count them keeps its own figures, also on a day it reports late or leaves one out:

- **the distance** from the odometer, on any car;
- **the energy** from how far the battery level fell, charges left out, on a fully electric car. A hybrid's engine charges its battery too, so its level says little about what was used;
- **the efficiency** from the two together.

The energy is as good as the battery size it is counted on. MG does not say which pack every MG4 EV Urban has (43 or 54 kWh), so if the figures look a quarter too high or too low, set your car's battery capacity in the vehicle settings.

There is no energy or efficiency for a day on which the car drove more than 2 km to or from a charger without a reading in between, or a long way with a charge in it that no reading caught: the charge hides what that drive took. The statistics fill in such cars' days the same way. A period with such a day in it shows its energy with ≈, the weekly and monthly summaries leave the total out, and the efficiency is over the other days.

### Distance since the last charge

Some cars do not report this themselves, or report more than the odometer moved since the charge. GarageStack then works it out from the odometer at the end of the last charge, and shows it with ≈. It takes that charge from a reading that caught it, from the end time the car reports, or from a battery level that climbed 2 points or more while the car stood still.

## Tyre history

Tap a tyre's pressure on the drawn car for a month of daily pressures of all four tyres, and how each one moved against the other three over the last two weeks. A tyre that falls behind while the others hold is a slow puncture, which also sends a [notification](NOTIFICATIONS.md#tyres-battery-and-fuel).

The colours of the dots follow the tyre pressures you set, see [The car](../CONFIGURATION.md#the-car).

## Temperature history

Tap a temperature beside the drawn car for:

- **Now**: inside, outside, and how far apart they are.
- **The last 48 hours**: both as a line, averaged per half hour. While the car sleeps it reports nothing, so the line runs straight to its next reading.
- **The last 30 days**: the coldest and the warmest it got outside each day. Once it got down to 2 °C, a dashed line marks where ice is possible.
- **Which days stood out**: the coldest and the warmest outside, the warmest inside, and how many days it got down to 2 °C.

The car measures the outside temperature itself, so in the sun it reads higher than the weather report.

## When the data is old

Once the car's last report is a day old, the dashboard says so above the cards, with when it reported. The data details it opens say what may have stopped it. [Troubleshooting](../TROUBLESHOOTING.md#the-data-is-old) has the rest.

## Directions to the car

The directions icon in the top-right corner of the dashboard's map opens walking directions to where the car is, and so does **Directions to car** in the car's marker on the map page. The dialog offers:

- walking directions on [OpenStreetMap](https://www.openstreetmap.org/directions), Google Maps or Apple Maps;
- a `geo:` link for a map app on your phone, such as Organic Maps or OsmAnd, which may open a pin rather than directions;
- the coordinates, to copy;
- **Share location**, which sends a link to the parked car's place, where the browser has a share sheet.

Good to know:

- **The position is the car's own last report**, not your phone's. It can be old or inaccurate, and the update time shown is not that of the GPS fix, which can be older.
- **There are no directions while the car drives**, or before it has reported a position.
- **Nothing is sent until you open a link.** The map provider then gets the car's position, and may ask for yours. GarageStack does not ask for your location, wake the car or send it a command.

## Live drive link

Let someone waiting for you follow your drive on a map, without an account.

1. Press the broadcast icon on the dashboard's map and choose **Make a link**.
2. Share or copy the address. It is shown once.

Whoever opens it sees the car, the route since the link was made, its speed and when it last reported, updated every 15 seconds.

- **Before you leave**, the link waits and shows nothing.
- **When you park, it ends**, and shows nothing more, not even where the car stopped. It also ends after the hours you chose (1 to 12), or at once with **Stop**.
- **A car can have five links open** at a time.

**The other person has to be able to reach GarageStack.** A link made on an address that only works at home or over your VPN opens nowhere else. With single sign-on there is nothing to set. Behind a sign-in proxy, let the page through: see [Behind a sign-in proxy](../HTTPS.md#behind-a-sign-in-proxy).

**How the link is protected.** GarageStack keeps only a hash of its token. The token comes after the `#` of the address, which browsers never send to a server, so it ends up in no access log. The API takes at most 30 requests a minute from one IP address for it.
