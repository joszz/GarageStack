# Map

![One trip from Amsterdam to The Hague, snapped to the roads and coloured green where it kept to the speed limit and red where it went over](../screenshots/desktop-map-trip.webp)

Every trip on one map, drawn along the roads you took, over a heatmap of the roads you drive most. Two panels hold the switches:

- **Layers**: what is drawn, such as the heatmap, the snapped lines, the speed limits, your phone's GPS points and the layers with places.
- **Filters**: the period, one [favourite route](TRIP_LOG.md#favourite-routes), and which fuel and charging stations to show.

- **Trips:** [snapped lines](#snapped-trip-lines), [speed limits](#speed-limits) and [place names](#place-names)
- **Layers:** [charging stations](#charging-stations), [fuel stations](#fuel-stations), [service areas](#motorway-service-areas), [speed cameras](#speed-cameras), and [parking, washes, air and garages](#car-parks-car-washes-air-pumps-and-garages)
- **The map itself:** [basemap](#basemap)

A trip is saved a few minutes after the car parks. To name, correct or export trips, see the [trip log](TRIP_LOG.md). To fill gaps in a trip with your phone's GPS, see [Phone GPS](../PHONE_GPS.md).

## Trips on the map

### Snapped trip lines

The car reports its position tens of seconds apart, so a line drawn straight between those points cuts every corner. When you select a trip, GarageStack asks [Valhalla](https://valhalla1.openstreetmap.de), an OpenStreetMap router, which roads it was driven on, and draws those. It needs no key.

- The raw line shows at once and is replaced when the answer arrives.
- The distance at the top of the map is then the snapped one, which is closer to the truth.
- Colouring by speed follows the snapped line too.

**Switch it off** with **Snap to roads** under **Layers**, or for everyone with `MAPMATCHING__ENABLED=false`. `MAPMATCHING__BASEURL` points it at your own Valhalla.

<details>
<summary>How it handles gaps and doubtful matches</summary>

- A trip with a hole in its data is matched in parts, with the hole left as a straight line. Valhalla refuses a trace with a jump wider than 10 km, which is what such a hole looks like.
- With few points, a router can return a likely route that is not the one taken. A match whose length no longer fits the points it came from is thrown away, and the raw line stays.
- Snapped trips are kept in the database for 30 days, so a trip is matched once however often you open it. A trip that matched nothing is tried again after a day.

</details>

### Speed limits

**Speed limits** under **Layers** colours the selected trip: green within the limit, red above it, grey where no limit is known. The legend says how far over the limit the trip went, and for how much of it a limit was known. The limits come from OpenStreetMap with the snapped line, so there is nothing to set up, but **Snap to roads** has to be on.

Keep in mind:

- **Not every road has a limit in OpenStreetMap.** A trip over only such roads keeps its ordinary colour.
- **Limits that change by time or by sign are not in the data.** A Dutch motorway with 100 by day and 130 at night is tagged 100, so a night drive there shows as over the limit.
- **Red starts at 5 km/h over the limit**, because speedometers read a little high and a reading is one moment, not an average.

### Place names

Trips are listed by where they went ("Zwolle to Deventer") instead of by date alone, and the dashboard's location card names the street the car is in. The names come from [Nominatim](https://nominatim.openstreetmap.org), OpenStreetMap's search service, without a key, in the language of the interface.

The public Nominatim takes about one request a second, so a new list of trips fills in over a few seconds. Answers are kept for 90 days ("nothing here" for a day), so each place is looked up once per language.

**Switch it off** with **Settings > Map > Show place names**, or for everyone with `GEOCODING__ENABLED=false`. Trips are then listed by date, and no coordinates are sent. `GEOCODING__BASEURL` points it at your own Nominatim.

## Map layers

Every layer is off until you switch it on under **Layers**.

| Layer | Cars | Loaded ahead around the car | Source |
| --- | --- | --- | --- |
| Charging stations (needs a free key) | PHEV, BEV | Yes | Open Charge Map |
| Fuel stations | HEV, PHEV | Yes | OpenStreetMap |
| Motorway service areas | All | Yes | OpenStreetMap |
| Speed cameras | All | Yes | OpenStreetMap |
| Car parks, car washes, air pumps, garages | All | No | OpenStreetMap |

**A new area can be slow the first time.** The OpenStreetMap layers come from the public [Overpass API](https://overpass-api.de), which can take from a few seconds to over 30. What was loaded is kept in the database for 7 days, so the next visit is instant. For the layers marked "Yes", the Worker loads everything within 100 km of the car ahead of time, at startup and every 6 hours. When a service says it is busy, GarageStack waits as long as it asks and shows what it has.

What the layers show is what volunteers have mapped, so completeness differs per area.

<details>
<summary>Which OpenStreetMap tags they come from</summary>

Something missing or wrong? Anyone can correct it on [OpenStreetMap](https://www.openstreetmap.org).

| Layer | Tags |
| --- | --- |
| Fuel stations | `brand` or `operator` for the brand filter |
| Motorway service areas | `highway=services` |
| Speed cameras | `highway=speed_camera`, with `maxspeed` for the limit |
| Car parks | `amenity=parking`, with `maxheight` for the height limit |
| Car washes | `amenity=car_wash` |
| Air pumps | `amenity=compressed_air`, or a fuel station with `compressed_air=yes` |
| Garages | `shop=car_repair` and `shop=tyres` |

The speed limits of a trip come from the roads' own `maxspeed`.

</details>

### Charging stations

Set `OPENCHARGEMAP_API_KEY` to a free [Open Charge Map](https://openchargemap.org/site/develop) key to get this layer.

- The marker shows whether the station works. Click it for the name, operator, address, and the connectors with their power.
- Under **Filters**, keep the stations between two power levels, such as 50 to 150 kW. Set the upper handle to 350+ for no upper limit.

### Fuel stations

Petrol and diesel stations. Under **Filters**, keep only:

- **the brands you choose**: a station without a brand in OpenStreetMap is then hidden;
- **the fuels you choose**: a station that does not list its fuels stays visible.

### Motorway service areas

Service areas and rest stops. Also useful in an electric car, as many have fast chargers.

### Speed cameras

Where OpenStreetMap knows a camera, with its limit, its kind (fixed, mobile site, average speed check, red light) and its operator, as far as those are mapped.

These are positions on a map. GarageStack does not warn you about a camera while you drive.

> [!IMPORTANT]
> Several countries, France and Germany among them, restrict showing a driver where cameras are. `SPEEDCAMERAS__ENABLED=false` removes the layer from your installation, and no camera data is fetched any more.

### Car parks, car washes, air pumps and garages

Four layers of their own:

- **Car parks**: multi-storey and underground car parks, park and ride, and car parks with a name, as far as they are open to the public. The popup has the kind, whether it charges, the height limit and the number of spaces. Small unnamed ones are left out, as they would bury the map.
- **Car washes**, with self-service and automatic ones marked.
- **Air pumps**, also those at fuel stations, for after a low tyre pressure alert.
- **Garages**: repair and tyre shops with their brand, so an MG dealer that is mapped as one says so.

## Basemap

The map underneath is drawn from OpenStreetMap vector tiles by [MapLibre GL](https://maplibre.org), served by [OpenFreeMap](https://openfreemap.org) without a key.

- **Colours.** It follows the app's dark or light theme. **Colourful maps** in Settings shows every map in full colour instead.
- **Labels** are in the language of the interface, or the local name where there is no translation.
- **Without WebGL**, or when the tile server cannot be reached, it falls back to the classic OpenStreetMap tiles.

**Your own tile server.** Build the frontend image with `MAP_STYLE_DARK`, `MAP_STYLE_LIGHT` and `MAP_STYLE_COLORFUL`, and allow its host in the Content-Security-Policy. See [Building from source](../CONFIGURATION.md#building-from-source).
