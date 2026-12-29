# My world

![My world: a map dark but for the ground the car has been on, a slider to see it grow, and the badges it earned](../screenshots/desktop-my-world.webp)

Everywhere the car has ever been: a map that fills in as you drive, a passport with a stamp for each town, and an album of the trips worth remembering. It is an extra to come across, so it is not in the menu and never notifies. Open it from the link at the end of **Statistics**, or from the details of a trip that added something to it.

- [Map](#map): the areas explored, and how they grew
- [Badges](#badges)
- [Passport](#passport): towns, visits and collections
- [Album](#album): trips worth remembering, as stamps
- [What is looked up](#what-is-looked-up)

It fills itself from the trips already saved, the ones from before this page included, and is kept per car. Hidden trips count nowhere. Edit, join or hide a trip and My world follows.

## Map

The map is dark until the car has been there. It is divided into hexagons of about 1 km²: one is uncovered when a trip runs through it, and stays uncovered. Zoomed out they are drawn together as bigger ones, but the count above the map stays that of the small ones.

- **Play** and the slider show your world as it was on any day, from the first trip to today.
- **New this month** picks out what this month added.
- A violet line runs round your **home ground**: where the car has been on 10 days or more.

This is not the [heatmap](MAP.md) on the Map page. The heatmap shows which roads you drive most in the period you picked; this shows where you have been at all.

A stretch of more than 5 km the car did not report on stays undiscovered, and of a [drive nobody saw](TRIP_LOG.md#drives-nobody-saw) only its two ends count.

## Badges

A badge appears once something happened, and there is no list of the ones still to come. The latest four show (eight on a wider screen), and the others lie in a pile: press it to see them all. You can put the oldest first, or show only the badges for the **road** or for **places**.

| Shape | For |
| --- | --- |
| Hexagon | 500, 1,000 and 2,500 areas explored, and further steps after that |
| Shield | 1,000, 5,000 and 10,000 on the odometer, in your own unit, and further steps after that |
| Flower | Firsts: a trip of over 100 km or miles, a town by the sea, another state or region, a charge away from home. Also the car's highest point, once that is 300 m above where it lives, and 10 towns visited, with further steps after that |

None is for speed, or for driving more than you would.

## Passport

![The passport: round stamps for the towns visited, each in its own pair of colours, with the others in a pile, beside the details of the picked town](../screenshots/desktop-my-world-passport.webp)

| Stamp | Means |
| --- | --- |
| Rectangle | The car drove through, or stayed less than an hour |
| Round, with the town's outline | A visit: an hour or more between arriving and leaving, short drives inside the town included |
| Round, with a scalloped edge and a count | It came back on other days. The date stays that of the first visit |

Each town gets the next pair of colours, so no two beside one another look the same. The region is under the name. Towns carry the name they have in their own language.

The latest few show, and the others lie in a pile: press it to see them all.

Open a stamp for the dates, the part of the town the car has seen, and its trips. There you can also:

- **correct it**: say it was a visit, or only passing through. **Automatic** leaves it to the time the car stayed;
- add a **note** and a **photo**;
- put it in a **collection** of your own, such as "Weekends at the coast", or start one. Collections show above the stamps once you have one.

## Album

![The album: trips as postage stamps, each with a scene, the trip's own route, its title, distance and postmark](../screenshots/desktop-my-world-album.webp)

Trips worth remembering come in by themselves, as stamps ready made: the route, the distance, the day and where it went. Open one to see why it is there, and to give it a title, another style or a photo.

| Reason | The trip |
| --- | --- |
| First visit | brought the car to a town for its first [visit](#passport) |
| Reunion | came back to a town after half a year |
| The sea, another state or region, the mountains | did what the style of that name below asks, for the first time in 30 days |
| Longest | was the longest until then, and 100 km or more |
| Badge | earned a [badge](#badges) |

So what your car does all the time, such as a commute along the coast, does not fill the album.

- **Star** any other trip in the [trip log](TRIP_LOG.md) to add it.
- **Take out** removes a stamp, and the star of its trip if it has one. The trip stays in the log. Star it there and the stamp is back, with the title, style and photo it had.
- A stamp you gave a title, style or photo stays, even if the trip loses its reason.

Each trip gets the style of what it did, and a style any trip has earned can go on every stamp.

| Style | Earned by a trip that |
| --- | --- |
| Coast | ended in a town by the sea |
| Mountain | climbed or came down 500 m or more |
| Night | was driven mostly after sunset |
| Border | crossed into another state, province or region |
| Debut | brought the car to its first new town of the year |
| Reunion | came back to a town after half a year |

Around the day a stamp's trip was a year ago, or a month, the album opens with it.

## Photos

A photo is made small in your browser first, which also leaves out the location the camera saved in it. It is kept in GarageStack's own database, so a [backup](../UPDATING_AND_BACKUP.md#backup-and-restore) has it, and is served only to who is signed in, or holds one of your [API tokens](../API.md). **Download everything** includes your photos, notes, titles and collections.

## What is looked up

Towns come from [Nominatim](https://nominatim.openstreetmap.org), as [place names](MAP.md#place-names) do, and work anywhere OpenStreetMap has towns. Only while the page or a trip's details are open, each town is asked about once, by one position in it, and then kept for good with its outline. The first time, a long history fills in over a few minutes.

Whether a town is by the sea is asked of [Overpass](https://overpass-api.de), once per town visited, by the town's outline.

With **Settings > Map > Show place names** off, or `GEOCODING__ENABLED=false`, nothing is looked up: the map, the odometer badges and the album still work, and the passport stays empty.

<details>
<summary>Where the map knows less</summary>

- **A town without a boundary on the map** gets a stamp with a star in place of its outline, and counts within about 5 km of where the car was. Wherever the car stops, the map is asked again.
- **The open country in England** belongs to a county rather than a town, so the county gets the stamp.
- **Where there is no town at all**, such as the Australian outback, there is no stamp. The areas count all the same.
- **A country without states or provinces** has its own name on the stamp instead.

</details>
