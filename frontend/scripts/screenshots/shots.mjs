// What the screenshot gallery holds: the devices it is taken on and every shot, with the steps that
// bring the app into the state the shot shows. Read by the script that takes them
// (scripts/screenshots.mjs) and by the check that keeps the gallery, its README and the website in
// step with this list (scripts/screenshots-check.mjs), so this module opens no browser itself.
//
// Adding a shot: add it to SHOTS below, take it with `pnpm screenshots <base URL> <file>`, and
// describe it in documentation/screenshots/README.md and site/screenshots.html. `pnpm
// screenshots:check` (part of `pnpm check` and CI) says what is still missing.

/** @typedef {import('@playwright/test').Page} Page */

/**
 * The windows the shots are taken in. `prefix` starts each file's name, so one shot gives a
 * `desktop-` and a `mobile-` file.
 */
export const DEVICES = {
  desktop: {
    prefix: 'desktop-',
    viewport: { width: 1280, height: 800 },
    deviceScaleFactor: 1,
  },
  mobile: {
    prefix: 'mobile-',
    viewport: { width: 390, height: 844 },
    deviceScaleFactor: 2,
    isMobile: true,
    hasTouch: true,
  },
  // Close-ups of the menu's status area at twice the density, so a small part stays sharp. The
  // window is taller than the desktop's so the page links end well above the area cropped.
  closeUp: {
    prefix: '',
    viewport: { width: 1280, height: 1000 },
    deviceScaleFactor: 2,
  },
}

/** How much of the menu a close-up shows: its full width and the bottom of the window. */
const CLOSE_UP = { width: 220, height: 340 }

/**
 * One shot of the gallery.
 *
 * @typedef {object} Shot
 * @property {string} file The file's name without the device prefix and `.webp`.
 * @property {string} path Where the shot starts, before `prepare`.
 * @property {(keyof typeof DEVICES)[]} [devices] Where it is taken; desktop and mobile when left out.
 * @property {'dark' | 'light'} [theme] Dark when left out.
 * @property {boolean} [signedOut] Taken before signing in.
 * @property {number} [hoursLater] Moves the browser's clock this far ahead, so the car's data has
 *   aged that long by the time the page opens. The shot gets a browser context of its own, since a
 *   clock is the context's.
 * @property {boolean} [fakeClock] Gives the page a clock the steps can run ahead
 *   (page.clock.fastForward), past a wait the app makes. Implied by `hoursLater`.
 * @property {boolean} [noLiveUpdates] Refuses the live updates hub, as when a proxy drops it.
 * @property {(page: Page) => Promise<void>} [prepare] Brings the page into the state the shot shows.
 * @property {(page: Page) => Promise<void>} [after] Undoes what `prepare` saved on the server.
 * @property {boolean} [scrolled] Keeps the page where `prepare` scrolled it, not at its top.
 * @property {boolean} [closeUp] Crops to the menu's status area (CLOSE_UP). A close-up is always a
 *   detail shot.
 * @property {boolean} [detail] One of the finer points: the website folds these away under its
 *   galleries (in the <details> of site/screenshots.html), so the page leads with the main pages.
 *   The gallery's README shows every shot.
 * @property {Animation} [animation] Takes the shot as a looping animated WebP instead of a still.
 */

/**
 * A shot that moves: `frames` pictures, `frameMs` apart. Before each, `frame` brings the page to
 * that moment, and the page's own CSS animations are set to it, so the road under the car scrolls
 * at its own pace whatever time a picture takes. Keep `frames * frameMs` a whole number of seconds,
 * so those animations (a second long, or a fraction of one) loop without a jump. Keep `frameMs` a
 * whole number of a screen's refreshes as well: 50 ms is 3 of them at 60 Hz and 6 at 120 Hz, so
 * every frame shows as long as the next. 80 ms, 4.8 refreshes, shows some frames for 4 and some
 * for 5, and the movement stutters.
 *
 * @typedef {object} Animation
 * @property {number} frames
 * @property {number} frameMs
 * @property {(page: Page, index: number, frames: number) => Promise<void>} frame
 */

/** @type {Shot[]} */
export const SHOTS = [
  { file: 'login', path: '/login', signedOut: true },
  { file: 'dashboard', path: '/' },
  { file: 'dashboard-light', path: '/', theme: 'light' },
  { file: 'dashboard-charging', path: '/', prepare: startCharging, after: stopCharging },
  { file: 'dashboard-charged', path: '/', prepare: finishCharging, after: stopCharging },
  // The New Year theme a few seconds into its fireworks, set off from the menu.
  { file: 'dashboard-new-year', path: '/', prepare: celebrateNewYear, after: backToDark },
  // The car driving on along the road, for the top of the README: the speed, the road under the
  // car, and the car and its route on the map, all moving.
  {
    file: 'dashboard-driving',
    path: '/',
    devices: ['desktop'],
    prepare: driveBack,
    animation: { frames: 120, frameMs: 50, frame: driveOn },
    after: driveBack,
  },
  {
    file: 'dashboard-map-backdrop',
    path: '/',
    // Only a window wide enough for it shows the map behind the dashboard.
    devices: ['desktop'],
    prepare: showMapBackdrop,
    after: hideMapBackdrop,
  },
  // Parked with the driver's door, a rear door, the boot and a window open, as the overview draws them.
  { file: 'dashboard-open', path: '/', detail: true, prepare: openUp, after: shutAll },
  { file: 'dashboard-edit', path: '/', prepare: editLayout },
  { file: 'dashboard-offline', path: '/', prepare: goOffline, after: goOnline },
  { file: 'hv-battery', path: '/', prepare: openHvBattery },
  // A live drive link just made, ready to share, from the broadcast button on the dashboard map.
  { file: 'live-trip-link', path: '/', detail: true, prepare: makeLiveLink, after: stopLiveLinks },
  // What whoever got such a link sees, without signing in: the car on its way.
  { file: 'live-trip', path: '/', prepare: openLiveTrip, after: stopLiveLinks },
  { file: 'map', path: '/map' },
  { file: 'map-trip', path: '/map', prepare: selectTrip },
  { file: 'statistics', path: '/statistics' },
  { file: 'statistics-energy', path: '/statistics', prepare: scrollToEnergy, scrolled: true },
  // The year so far: its totals and highlights, the distance per month, the days on the road.
  { file: 'year-review', path: '/year-in-review' },
  { file: 'trip-log', path: '/trip-log' },
  { file: 'trip-edit', path: '/trip-log', prepare: openTripEditor },
  {
    file: 'trip-log-route',
    path: '/trip-log',
    detail: true,
    prepare: filterTripLogOnRoute,
    after: unfilterTripLog,
  },
  // The trip both demo drivers' phones went along on, its details asking who drove. Only a window
  // wide enough shows the details beside the list.
  {
    file: 'trip-log-driver',
    path: '/trip-log',
    devices: ['desktop'],
    detail: true,
    prepare: askWhoDrove,
    after: unfilterTripLog,
    scrolled: true,
  },
  { file: 'charge-history', path: '/charge-history', prepare: openChargeSession },
  // The coming week, what comes up next, and the panels under them.
  { file: 'planner', path: '/planner' },
  // A climate schedule that starts a quarter of an hour before the car usually leaves home, with
  // the weekday routine learned from its trips.
  {
    file: 'climate-schedule-departure',
    path: '/planner',
    detail: true,
    prepare: openDepartureSchedule,
  },
  // Climate kept on longer than the car's own 10 minutes: choosing how long, and a run going on.
  {
    file: 'climate-run-length',
    path: '/',
    detail: true,
    prepare: chooseClimateRun,
    after: climateOff,
  },
  { file: 'climate-run', path: '/', detail: true, prepare: startClimateRun, after: climateOff },
  { file: 'settings', path: '/', prepare: openSettings },
  { file: 'settings-vehicle', path: '/', prepare: openVehicleSettings },
  // The Data & API tab: API tokens, and the webhooks notifications also go to.
  { file: 'settings-data', path: '/', detail: true, prepare: openDataSettings },
  // Walk-away locking: when it locks a car left unlocked, and when it last did.
  { file: 'settings-auto-lock', path: '/', detail: true, prepare: openAutoLockSettings },
  { file: 'logs', path: '/logs', prepare: showWorkerLog },
  // A desktop has the menu beside every page already; a phone opens it from the top bar.
  { file: 'menu', path: '/', devices: ['mobile'], prepare: openMenu },
  // The bar a phone can have along the bottom of the screen instead (Settings > General), the
  // page that is open marked and the cards scrolling on under its frosted glass.
  {
    file: 'bottom-nav',
    path: '/',
    devices: ['mobile'],
    prepare: showBottomBar,
    after: showMenuButton,
  },
  { file: 'notifications', path: '/', prepare: openNotifications },
  { file: 'connection', path: '/', detail: true, prepare: openConnection },
  { file: 'data-details', path: '/', detail: true, hoursLater: 30, prepare: openDataDetails },
  { file: 'account', path: '/', detail: true, prepare: openAccount },
  // What changed since the installed version, with two newer releases out.
  { file: 'whats-new', path: '/', detail: true, prepare: openWhatsNew, after: takeReleasesBack },
  // Where the 12 V battery rested each day of the last month, from its dashboard card.
  { file: 'battery-12v', path: '/', detail: true, prepare: open12vBattery },
  // The temperatures over two days and a month, from the readings beside the car.
  { file: 'temperature-history', path: '/', detail: true, prepare: openTemperatureHistory },

  // The menu's status area in each state it can be in.
  // The places the car went to, on the map and by how often, from the statistics.
  { file: 'visited-places', path: '/statistics', detail: true, prepare: openVisitedPlaces },
  { file: 'status-online', path: '/', devices: ['closeUp'], closeUp: true },
  {
    file: 'status-refreshing',
    path: '/',
    devices: ['closeUp'],
    closeUp: true,
    prepare: startRefresh,
  },
  {
    file: 'status-car-offline',
    path: '/',
    devices: ['closeUp'],
    closeUp: true,
    fakeClock: true,
    prepare: carOffline,
    after: carOnline,
  },
  {
    file: 'status-signed-out',
    path: '/',
    devices: ['closeUp'],
    closeUp: true,
    prepare: gatewaySignedOut,
    after: gatewaySignedIn,
  },
  { file: 'status-data-aging', path: '/', devices: ['closeUp'], closeUp: true, hoursLater: 30 },
  { file: 'status-data-stale', path: '/', devices: ['closeUp'], closeUp: true, hoursLater: 50 },
  {
    file: 'status-live-paused',
    path: '/',
    devices: ['closeUp'],
    closeUp: true,
    noLiveUpdates: true,
    prepare: liveUpdatesPaused,
  },
  {
    file: 'status-no-server',
    path: '/',
    devices: ['closeUp'],
    closeUp: true,
    prepare: goOffline,
    after: goOnline,
  },
]

/** The install screenshots in the app's manifest (vite.config.ts), copied from these shots. */
export const MANIFEST = { dashboard: 'home', map: 'map', statistics: 'statistics' }

/** Whether the website folds the shot away with the other finer points (see Shot.detail). */
export function isDetail(shot) {
  return Boolean(shot.detail || shot.closeUp)
}

/** Every file a shot gives, by name, with the device it is taken on. */
export function shotFiles(shot) {
  return (shot.devices ?? ['desktop', 'mobile']).map((device) => ({
    device,
    name: `${DEVICES[device].prefix}${shot.file}.webp`,
  }))
}

/** The part of the window a close-up keeps: the bottom of the menu, at its full width. */
export function closeUpClip(device) {
  const { height } = DEVICES[device].viewport
  return { x: 0, y: height - CLOSE_UP.height, ...CLOSE_UP }
}

// ── Steps ─────────────────────────────────────────────────────────────────────────────────────
// Each finds the controls by their accessible names or the classes the app's own tests use, so a
// change of layout does not break them; a control that is gone fails the run within 30 seconds.

/** Loaded, skeletons gone, and a moment for the maps' tiles and the charts' animations. */
export async function settled(page) {
  await page.waitForLoadState('networkidle').catch(() => {})
  await page
    .waitForFunction(() => !document.querySelector('.skeleton'), null, { timeout: 20_000 })
    .catch(() => {})
  await page.waitForTimeout(3000)
}

/** Saves a section of the demo account's settings, as the settings dialog does. */
export async function saveSettings(page, section, changes) {
  await post(page, `/api/settings/${section}`, changes, 'PATCH')
}

async function post(page, url, body, method = 'POST') {
  const status = await page.evaluate(
    async ({ url, body, method }) => {
      const response = await fetch(url, {
        method,
        headers: { 'Content-Type': 'application/json' },
        credentials: 'include',
        body: JSON.stringify(body),
      })
      return response.status
    },
    { url, body, method },
  )
  if (status >= 300) throw new Error(`${method} ${url} answered ${status}`)
}

// Each page's first VIN, asked for once: an animation wants it at every frame, and that many
// requests run into the API's rate limit (120 a minute).
const vins = new WeakMap()

/**
 * The VIN of the car the account opens on, for the demo endpoints that act on one car.
 *
 * @param {Page} page
 * @returns {Promise<string>}
 */
async function firstVin(page) {
  if (!vins.has(page)) {
    vins.set(
      page,
      await page.evaluate(async () => {
        const response = await fetch('/api/vehicles', { credentials: 'include' })
        const [car] = await response.json()
        return car.vin
      }),
    )
  }
  return vins.get(page)
}

// The car's map across the whole dashboard, the cards over it (Settings > General).
async function showMapBackdrop(page) {
  await saveSettings(page, 'dashboard', { mapBackdrop: true })
  await page.reload()
  await settled(page)
}

async function hideMapBackdrop(page) {
  await saveSettings(page, 'dashboard', { mapBackdrop: false })
}

// How far the demo car drives on in the animation, of the 1.15 km of road it has ahead of its trip
// in progress (DemoCars.ZsEv.cs). The dashboard's map keeps the whole trip in view around the car,
// and about 0.6 km on it zooms out a step, which in a loop looks like a jump: stay short of that.
const DRIVE_ON_KM = 0.55

// The car a step further along the road. The demo sends the new reading to the page live, as a car
// does; the pause gives the dashboard time to take it and the map to draw where the car is now.
async function driveOn(page, index, frames) {
  const km = (DRIVE_ON_KM * index) / frames
  await post(page, `/api/demo/status/${await firstVin(page)}`, { drivenOnKm: km })
  await page.waitForTimeout(600)
}

// The car back where its trip in progress had got to, as the other shots show it.
async function driveBack(page) {
  await post(page, `/api/demo/status/${await firstVin(page)}`, { drivenOnKm: 0 })
}

// The layout editor: with a mouse from the header's button, with Reset beside Done; on a phone
// from a long press on a card, with the bar floating at the bottom.
async function editLayout(page) {
  if (page.viewportSize().width >= 768) {
    await page.getByRole('button', { name: 'Edit layout' }).click()
  } else {
    // The car at the top: the cards below it start under the fold of a phone.
    await longPress(page, page.locator('.overview-row.long-press-cards > *').first())
  }
  await page
    .getByRole('toolbar')
    .or(page.getByRole('button', { name: 'Done' }))
    .first()
    .waitFor()
  // Caught mid-wiggle, the way it looks.
  await page.waitForTimeout(800)
}

// A touch that rests on the element, as a finger does: the pointer events say "touch". The element
// has to be inside the window.
async function longPress(page, locator) {
  const box = await locator.boundingBox()
  const point = { x: box.x + box.width / 2, y: box.y + box.height / 2 }
  const cdp = await page.context().newCDPSession(page)
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [point] })
  await page.waitForTimeout(800)
  await cdp.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })
  await cdp.detach()
}

// The car as last loaded, once the connection to GarageStack is gone.
async function goOffline(page) {
  await page.context().setOffline(true)
  await page.getByText('No connection to GarageStack').first().waitFor({ timeout: 30_000 })
  await page.waitForTimeout(500)
}

async function goOnline(page) {
  await page.context().setOffline(false)
}

// The car parked at home and charging, as the demo controls do it (the demo car starts on the road,
// and a car does not charge while it drives). The demo sends the new reading to the page live, so
// the overview's charge ring appears without a reload; the pause lets it settle.
async function startCharging(page) {
  const status = `/api/demo/status/${await firstVin(page)}`
  await post(page, status, { driving: false })
  // From the same level every time: the charged shot leaves the battery at its target.
  await post(page, status, { evSocPercent: 65, isCharging: true })
  await page.locator('.charge-readout').waitFor()
  await page.waitForTimeout(800)
}

// The charge done: the car still plugged in at the level it was set to stop at, so the overview's
// cable and ring turn from green to blue. The demo ZS EV stops at 80%.
async function finishCharging(page) {
  await startCharging(page)
  const status = `/api/demo/status/${await firstVin(page)}`
  await post(page, status, { evSocPercent: 80 })
  await post(page, status, { isCharging: false })
  await page.locator('.tyre-car-wrap--charge-complete .charge-readout').waitFor()
  await page.waitForTimeout(800)
}

// The car unplugged and back on the road where its trip in progress had got to, as the other shots
// show it.
async function stopCharging(page) {
  const status = `/api/demo/status/${await firstVin(page)}`
  await post(page, status, { isCharging: false })
  await post(page, status, { driving: true })
  await driveBack(page)
}

// Which parts of the car stand open in the shot of an open car.
const OPEN_PARTS = ['driverDoorOpen', 'rearRightDoorOpen', 'trunkOpen', 'passengerWindowOpen']

async function openUp(page) {
  const status = `/api/demo/status/${await firstVin(page)}`
  await post(page, status, { driving: false, isLocked: false })
  await post(page, status, Object.fromEntries(OPEN_PARTS.map((part) => [part, true])))
  await page.locator('.car-opening--boot').waitFor()
  await page.waitForTimeout(800)
  // An open window's glow, which breathes, at its brightest.
  await page.evaluate(() =>
    document
      .getAnimations()
      .filter((animation) => animation.animationName === 'car-window-breathe')
      .forEach((animation) => animation.cancel()),
  )
}

// Shut and locked again, and back on the road, as the other shots show the car.
async function shutAll(page) {
  const status = `/api/demo/status/${await firstVin(page)}`
  await post(page, status, Object.fromEntries(OPEN_PARTS.map((part) => [part, false])))
  await post(page, status, { isLocked: true, driving: true })
  await driveBack(page)
}

// The high-voltage battery's details, with the charge limit and target an electric car can set.
async function openHvBattery(page) {
  await page
    .getByRole('button', { name: /HV battery/i })
    .first()
    .click()
  await page.getByRole('dialog').waitFor()
  await page.waitForTimeout(500)
}

async function makeLiveLink(page) {
  await page
    .getByRole('button', { name: /Live drive link/i })
    .first()
    .click()
  await page.getByRole('dialog').waitFor()
  await page.getByRole('button', { name: /Make a link/i }).click()
  await page.locator('.live-links__url').waitFor()
  await page.waitForTimeout(500)
}

// The demo car is on the road, so a link made now shows it driving.
async function openLiveTrip(page) {
  const vin = await firstVin(page)
  const token = await page.evaluate(async (vin) => {
    const response = await fetch(`/api/vehicles/${vin}/live-links`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      credentials: 'include',
      body: JSON.stringify({ hours: 2 }),
    })
    return (await response.json()).token
  }, vin)
  await page.goto(new URL(`/live#${token}`, page.url()).href)
  await page.locator('.live-trip__map .leaflet-marker-icon').waitFor()
  await settled(page)
}

// Stops every live link of every demo car, so none is left open for the next run. Through the
// context's own requests: the page may be on its way somewhere else by then.
async function stopLiveLinks(page) {
  const origin = new URL(page.url()).origin
  const cars = await (await page.request.get(`${origin}/api/vehicles`)).json()
  for (const { vin } of cars) {
    const links = await (await page.request.get(`${origin}/api/vehicles/${vin}/live-links`)).json()
    for (const link of links) {
      await page.request.delete(`${origin}/api/vehicles/${vin}/live-links/${link.id}`)
    }
  }
}

// The energy and efficiency charts further down the statistics.
async function scrollToEnergy(page) {
  await page
    .getByText(/Energy used per day/i)
    .first()
    .evaluate((title) => {
      const main = document.querySelector('.main-content')
      const chart = title.closest('.card') ?? title
      // The phone's top bar lies over the top of the column, so the chart stops under it.
      const top = parseFloat(getComputedStyle(main).scrollPaddingTop) || 0
      const offset = chart.getBoundingClientRect().top - main.getBoundingClientRect().top
      main.scrollBy({ top: offset - top - 16 })
    })
  await page.waitForTimeout(1500)
}

// One trip, snapped to the roads and coloured against the speed limits, as the gallery shows it.
async function selectTrip(page) {
  const trips = page.locator('.trip-list__button')
  // A drive down the motorway to The Hague, near the top of the list, so the speed limits have
  // a long road to colour. Check this shot after a change to the demo's trips: without that trip
  // it falls back to the newest one.
  const toTheHague = trips.filter({ hasText: /Amsterdam\s*The Hague/ }).first()
  await ((await toTheHague.count()) > 0 ? toTheHague : trips.first()).click()
  await settled(page)
}

// The route editor for the newest trip, opened the way a driver opens it: from the trip's details.
async function openTripEditor(page) {
  await page.locator('.list-row__select').first().click()
  await page.getByRole('link', { name: 'Edit route' }).first().click()
  await page.waitForURL(/\/trips\/\d+\/edit$/)
  await settled(page)
  // The map is new here, so its vector basemap starts from nothing: give its tiles time to draw.
  await page.waitForTimeout(5000)
}

// The trip log narrowed to the demo's Home to Utrecht route: its usual time above the totals, and
// only its runs in the list. Its runs are 12 to 25 days old, so the year they fall in is shown
// (around New Year that can split them over two years).
async function filterTripLogOnRoute(page) {
  const vin = await firstVin(page)
  const routes = await page.evaluate(async (url) => {
    const response = await fetch(url, { credentials: 'include' })
    return response.json()
  }, `/api/vehicles/${vin}/favourite-routes`)
  const utrecht = routes.find((route) => route.name === 'Home to Utrecht')
  const year = new Date(Date.now() - 25 * 24 * 60 * 60 * 1000).getFullYear()
  await saveSettings(page, 'ui', {
    tripLogPeriod: { year, month: null },
    tripLogRouteId: utrecht.id,
  })
  await page.reload()
  await page.locator('.trip-log-route .status-card').waitFor()
  await settled(page)
}

// The year's trips, so the shared trip is listed whatever day the demo started, with that trip
// picked in the middle of the list and its details scrolled to who drove.
async function askWhoDrove(page) {
  await saveSettings(page, 'ui', { tripLogPeriod: { year: new Date().getFullYear(), month: null } })
  await page.reload()
  const row = page.locator('.trip-log-item', { has: page.locator('.trip-log-item__ask-driver') })
  await row.locator('.list-row__select').click()
  const question = page.locator('.list-detail__panel .trip-log-detail__ask-driver')
  await question.waitFor()
  await row.evaluate((el) => el.scrollIntoView({ block: 'center' }))
  await question.evaluate((el) => {
    const panel = el.closest('.list-detail__panel')
    panel.scrollTop += el.getBoundingClientRect().top - panel.getBoundingClientRect().top - 160
  })
  await settled(page)
}

async function unfilterTripLog(page) {
  await saveSettings(page, 'ui', { tripLogPeriod: null, tripLogRouteId: null })
}

// On a desktop the newest charge session shows beside the list, with where it charged and its
// power curve; a phone has no room for both that and the list, so it shows the list.
async function openChargeSession(page) {
  if (page.viewportSize().width < 768) return
  await page.locator('.list-detail__panel .charge-history-detail').waitFor()
  await settled(page)
  // The session's map is new, so give its tiles time to draw.
  await page.waitForTimeout(5000)
}

// The climate dialog from its card, with the demo car's climate off to start from. The demo
// carries the command out two seconds later and the page hears of it live: a reload instead
// leaves the software-drawn map stalling the screenshot behind a dialog.
async function openClimate(page) {
  await climateOff(page)
  await page.waitForTimeout(3000)
  await page
    .getByRole('button', { name: /^Climate control/ })
    .first()
    .click()
  await page.getByRole('dialog').waitFor()
}

// Switching climate on, with how long to keep it on chosen.
async function chooseClimateRun(page) {
  await openClimate(page)
  await page.getByRole('switch', { name: 'Climate control' }).check()
  await page.getByRole('button', { name: '30 min', exact: true }).click()
  // Pressing the chip scrolls a phone's dialog down to it; the shot shows the dialog from its title.
  await page.getByRole('dialog').evaluate((dialog) => {
    for (const element of [dialog, ...dialog.querySelectorAll('*')]) element.scrollTop = 0
  })
  await page.waitForTimeout(500)
}

// A run going on: when it ends, and the button that keeps climate on ten minutes more. Started
// as the dialog's Apply does, through the API: a software-drawn page still busy with the Apply
// takes longer than a shot may to give its screenshot.
async function startClimateRun(page) {
  const vin = await firstVin(page)
  await post(page, `/api/vehicles/${vin}/commands/climate`, { value: 'on' })
  await page.waitForTimeout(3000)
  await post(page, `/api/vehicles/${vin}/climate-run`, { mode: 'on', minutes: 30 }, 'PUT')
  await page
    .getByRole('button', { name: /^Climate control/ })
    .first()
    .click()
  await page.getByRole('dialog').waitFor()
  await page.getByText(/Keeps climate on until/).waitFor()
  await page.waitForTimeout(500)
}

// Switching climate off also ends the run.
async function climateOff(page) {
  await post(page, `/api/vehicles/${await firstVin(page)}/commands/climate`, { value: 'off' })
}

// The menu, from the top bar's button on a phone. On a desktop it is always there.
async function openMenu(page) {
  if (page.viewportSize().width >= 768) return
  await page.locator('.hamburger').click()
  await page.locator('.sidebar--open').waitFor()
  // The drawer slides in.
  await page.waitForTimeout(600)
}

// A phone's bottom bar in place of the menu button (Settings > General).
async function showBottomBar(page) {
  await saveSettings(page, 'ui', { phoneNavigation: 'bar' })
  await page.reload()
  await settled(page)
}

async function showMenuButton(page) {
  await saveSettings(page, 'ui', { phoneNavigation: 'menu' })
}

// The settings dialog on its first tab, from the menu.
async function openSettings(page) {
  await openMenu(page)
  await page.getByRole('button', { name: 'Settings', exact: true }).first().click()
  await page.getByRole('tablist').waitFor()
  await page.waitForTimeout(500)
}

// The Vehicle tab: the car's type, its own battery, tyre and alert levels.
async function openVehicleSettings(page) {
  await openSettings(page)
  await page.getByRole('tab', { name: 'Vehicle' }).click()
  await page.waitForTimeout(500)
}

// The Data & API tab, scrolled so the API tokens' list and the webhooks are both in view.
async function openDataSettings(page) {
  await openSettings(page)
  await page.getByRole('tab', { name: 'Data & API' }).click()
  await page.getByRole('button', { name: 'Add webhook' }).waitFor()
  await page
    .getByText('Webhooks', { exact: true })
    .evaluate((label) => label.closest('.settings-toggle').scrollIntoView({ block: 'end' }))
  await page.waitForTimeout(500)
}

// The New Year theme with its effects on, whatever this machine says about motion, and a show set
// off from the menu. The button is pressed three times so the sky is full, and the shot is taken
// before the year is spelled out across the cards. On a phone the menu is closed, so the button is
// pressed without opening it.
async function celebrateNewYear(page) {
  await saveSettings(page, 'ui', { theme: 'new-year', themeEffects: true })
  await page.reload()
  await settled(page)
  for (let press = 0; press < 3; press++) {
    await page.locator('.fireworks-btn').evaluate((button) => button.click())
    await page.waitForTimeout(450)
  }
  await page.waitForTimeout(700)
}

async function backToDark(page) {
  await saveSettings(page, 'ui', { theme: 'dark', themeEffects: null })
}

// Walk-away locking on the Vehicle tab, scrolled to the top of the dialog's panel.
async function openAutoLockSettings(page) {
  await openVehicleSettings(page)
  await page
    .getByText('Lock when left unlocked', { exact: true })
    .evaluate((label) => label.closest('.settings-toggle').scrollIntoView({ block: 'start' }))
  await page.waitForTimeout(500)
}

// The demo's Work schedule, which starts before the car usually leaves home, opened from its card
// once the preview of the routine has come in.
async function openDepartureSchedule(page) {
  await page
    .getByRole('button', { name: /before leaving Home/ })
    .first()
    .click()
  await page.getByText(/^Usually leaves Home/).waitFor()
  await page.waitForTimeout(500)
}

// The Worker's entries: the newest of all are the requests this script itself just made.
async function showWorkerLog(page) {
  await page.getByRole('button', { name: 'Worker', exact: true }).click()
  await settled(page)
}

// The notifications on their Active tab: the bell in a phone's top bar, the menu's button on a
// desktop. Both are named for the unread count, so they are found by how the name starts.
async function openNotifications(page) {
  await page
    .getByRole('button', { name: /^Notifications/ })
    .first()
    .click()
  await page.getByRole('tab', { name: 'Active' }).waitFor()
  await page.waitForTimeout(500)
}

// The 12 V battery's last month, from its dashboard card, once its chart has drawn.
async function open12vBattery(page) {
  const card = page.locator('.status-card', { hasText: '12V' }).first()
  await card.scrollIntoViewIfNeeded()
  await card.click()
  await page.getByRole('dialog').locator('canvas').waitFor()
  await page.waitForTimeout(1000)
}

async function openTemperatureHistory(page) {
  await page.locator('.diagram-temperature--exterior').click()
  await page.getByRole('dialog').locator('canvas').first().waitFor()
  await page.waitForTimeout(1000)
}

// Every place of every trip, once its address is in and the map has its tiles.
async function openVisitedPlaces(page) {
  await page
    .getByRole('button', { name: /Places visited/i })
    .first()
    .click()
  const dialog = page.getByRole('dialog')
  await dialog.getByRole('button', { name: 'All trips' }).click()
  await dialog.locator('.visited-row').first().waitFor()
  await page.waitForTimeout(15_000)
}

// What is known about the car's connection, from the menu's connection button.
async function openConnection(page) {
  await openMenu(page)
  await page.locator('.sidebar-connection-btn').click()
  await page.getByRole('dialog').waitFor()
  await page.waitForTimeout(500)
}

// When the data was fetched and reported, from the menu's info button, here with the car's last
// report a day and more old (hoursLater), so the dialog says it should have reported by now.
async function openDataDetails(page) {
  await openMenu(page)
  await page.locator('.sidebar-data-btn').click()
  await page.getByRole('dialog').waitFor()
  await page.waitForTimeout(500)
}

// The account, from the name at the bottom of the menu.
async function openAccount(page) {
  await openMenu(page)
  await page.locator('.sidebar-account-btn').click()
  await page.getByRole('dialog').waitFor()
  await page.waitForTimeout(500)
}

// What's new, from the newer release at the bottom of the menu, which the demo only has when told.
async function openWhatsNew(page) {
  await post(page, '/api/demo/releases', { newerOut: true })
  await page.reload()
  await settled(page)
  await openMenu(page)
  await page.locator('.app-meta__version').click()
  await page.getByRole('dialog').locator('.release-item').first().waitFor()
  await page.waitForTimeout(500)
}

async function takeReleasesBack(page) {
  await post(page, '/api/demo/releases', { newerOut: false })
}

// Refresh caught turning: it turns for at least two seconds after the press.
async function startRefresh(page) {
  await page.locator('.sidebar-refresh-btn').click()
  await page.waitForTimeout(300)
}

// The car out of reach. The app waits two minutes before calling a car offline that went offline
// while it watched (useSettledAvailability), so the page opens again on a car offline already;
// should it still have opened on the car as this browser saved it, the shot's own clock
// (fakeClock) then runs past that wait.
async function carOffline(page) {
  await post(page, `/api/demo/status/${await firstVin(page)}`, { isAvailable: false })
  await page.reload()
  await settled(page)
  await page.clock.fastForward('03:00')
  await page.locator('.sidebar-connection-btn--offline').waitFor()
}

async function carOnline(page) {
  await post(page, `/api/demo/status/${await firstVin(page)}`, { isAvailable: true })
}

// The gateway unable to sign in to the MG account, which the menu puts before the car's state.
async function gatewaySignedOut(page) {
  await post(page, '/api/demo/gateway', { signedIn: false })
  await page.reload()
  await settled(page)
  await page.locator('.sidebar-connection-btn--signedOut').waitFor()
}

async function gatewaySignedIn(page) {
  await post(page, '/api/demo/gateway', { signedIn: true })
}

// The live updates refused (noLiveUpdates), so the menu says they are paused.
async function liveUpdatesPaused(page) {
  await page.getByText('Live updates paused').waitFor()
}
