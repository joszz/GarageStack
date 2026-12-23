# Remote control

- [Sending a command](#sending-a-command)
- [Keeping climate on longer](#keeping-climate-on-longer)
- [Walk-away locking](#walk-away-locking)

To switch climate on by itself at a set time, see [Climate schedules](PLANNER.md#climate-schedules).

## Sending a command

From the dashboard's cards:

| Every car | Plug-in cars |
| --- | --- |
| Climate, the fan only, or the front defrost | Start or stop charging |
| Lock or unlock | Lock or unlock the charging cable |
| Open the boot | Battery heating on or off |
| Sound the horn and flash the lights | The charging and battery heating schedules |
| | The charge current limit, and the charge target where the car takes one |

- **You hear how it ended.** Each command says whether the car carried it out, the reason if MG's servers refused it, and that the car never answered if it did not.
- **The doors show as locked or unlocked only once the car has done it.**
- **Some ask for a second tap**: unlocking the car, opening the boot, stopping a charge and unlocking the cable.
- **Each command is logged** with the account that sent it, under `GarageStack.Commands` on the [Logs](APP_AND_SETTINGS.md#logs) page.

## Keeping climate on longer

![The climate dialog during a run: climate kept on until the run ends, with a +10 min button](../screenshots/desktop-climate-run.webp)

MG cars switch remote climate off after 10 minutes. GarageStack can keep it on for 10, 20, 30 or 40: it starts climate again each time the car's 10 minutes run out. This runs on the server, so you can close the browser.

- **The default** is `CLIMATE_RUN_MINUTES` (10 unless you set it), or the car's own under **Settings > Vehicle**.
- **Ten minutes more.** The climate card says until when climate is on. **+10 min** adds ten minutes, up to 40 from now. A notification offers the same about two minutes before the end.
- **It ends early** when you switch climate off, in GarageStack or in the MG app, or drive off.
- **When the car refuses.** Some cars may take only a few remote starts in a row. The run then ends with a notification, and the card says so for half an hour.

## Walk-away locking

MG cars do not lock themselves when you walk away: the official app only warns. Switch on **Lock when left unlocked** under **Settings > Vehicle**, and GarageStack locks the car for you.

**When it locks.** The car does not report where its key is, so GarageStack goes by what it does report: unlocked for 5 minutes after parking, with every door, the boot and the bonnet closed. That is usually 7 to 10 minutes after you park. A car with a door open is not locked; **Door left open** tells you instead.

**How often.** At most once per parking.

**What you hear.** **Car locked automatically** when the car confirms it. If the car refused or did not answer, you get **Car left unlocked** with a **Lock** button. **Settings > Vehicle** shows when the last lock was and why.

### Two settings

- **Wait after parking** (0 to 60 minutes) holds the lock back, for a car you often leave open while unloading. Past about 10 minutes the car no longer reports, so the lock goes by its last state. If you locked it yourself in the meantime, nothing changes.
- **Also lock when my phone walks away** locks as soon as a phone that was at the car is further away than you choose (50 to 1000 m), without waiting the 5 minutes. It needs [Phone GPS](../PHONE_GPS.md): the installed app open on screen, or a linked Dawarich tracker. It works during the first hour after parking.

### Sitting in the parked car

With the phone setting on, the car is not locked while a phone is within 30 m of it, so it does not lock you in.

<details>
<summary>How old a phone's position may be</summary>

- **From Dawarich: 15 minutes.** A phone that keeps still often stops sending its position, so an older one still counts. After that, the 5 minutes rule locks the car.
- **From the app: 3 minutes.** It sends one every minute while it is open, even standing still. Closing the app as you leave therefore does not keep the car unlocked.

With the car right by the house, a phone indoors can count as at the car. The lock then waits until its position is too old.

</details>
