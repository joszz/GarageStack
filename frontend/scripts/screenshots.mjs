// Takes the screenshot gallery (documentation/screenshots) and the install screenshots in the
// app's manifest (public/screenshot-*.webp) from a running demo, so they show the app as it is.
// documentation/screenshots/README.md says when and how to run it; the shots themselves, and the
// steps that set each one up, are in scripts/screenshots/shots.mjs.
//
//   pnpm screenshots [base URL] [file ...]     take them all, or only the shots named
//   pnpm screenshots --list                    print the shots' names
//
// The base URL is http://localhost:8080 (the demo Docker stack) when left out. Names are the
// `file` of a shot (dashboard-edit, status-signed-out) and take it on each device it has.
//
// Environment: DEMO_USERNAME and DEMO_PASSWORD (demo/demo by default), CHROMIUM_PATH for a
// browser other than Playwright's own, HTTPS_PROXY for the map tiles behind a proxy.
import { copyFile, writeFile } from 'node:fs/promises'
import { chromium } from '@playwright/test'
import {
  DEVICES,
  MANIFEST,
  SHOTS,
  closeUpClip,
  saveSettings,
  settled,
  shotFiles,
} from './screenshots/shots.mjs'

const args = process.argv.slice(2)
if (args.includes('--list')) {
  for (const shot of SHOTS)
    console.log(
      shotFiles(shot)
        .map((file) => file.name)
        .join('  '),
    )
  process.exit(0)
}

const base = (args[0] ?? 'http://localhost:8080').replace(/\/$/, '')
const only = new Set(args.slice(1))
const unknown = [...only].filter((name) => !SHOTS.some((shot) => shot.file === name))
if (unknown.length > 0) {
  console.error(`screenshots: no shot called ${unknown.join(', ')} (see pnpm screenshots --list)`)
  process.exit(1)
}

const docs = new URL('../../documentation/screenshots/', import.meta.url)
const publicDir = new URL('../public/', import.meta.url)
const HOUR_MS = 3_600_000

const browser = await chromium.launch({
  executablePath: process.env.CHROMIUM_PATH || undefined,
  // A software GPU, so the vector basemap draws in a headless browser instead of staying blank.
  args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'],
  // Playwright sends even localhost through a proxy unless told otherwise.
  proxy: process.env.HTTPS_PROXY
    ? { server: process.env.HTTPS_PROXY, bypass: 'localhost,127.0.0.1' }
    : undefined,
})

try {
  const wanted = SHOTS.filter((shot) => only.size === 0 || only.has(shot.file))
  // One browser context per device and theme, signed in once, and a fresh page per shot, so a
  // connection refused for one shot never reaches the next.
  for (const device of Object.keys(DEVICES)) {
    for (const theme of ['dark', 'light']) {
      const shots = wanted.filter(
        (shot) =>
          (shot.theme ?? 'dark') === theme &&
          shotFiles(shot).some((file) => file.device === device),
      )
      if (shots.length > 0) await shoot(device, theme, shots)
    }
  }
  await copyManifestShots(wanted)
} finally {
  await browser.close()
}

async function shoot(device, theme, shots) {
  const { prefix } = DEVICES[device]
  const context = await newContext(device, theme)
  try {
    // The sign-in page first, while no one is signed in; it follows the browser's theme.
    for (const shot of shots.filter((shot) => shot.signedOut)) {
      await capture(context, `${prefix}${shot.file}.webp`, shot)
    }
    const signedIn = shots.filter((shot) => !shot.signedOut)
    if (signedIn.length === 0) return
    await signIn(context, theme)
    const session = await context.storageState()
    for (const shot of signedIn) {
      const file = `${prefix}${shot.file}.webp`
      if (!shot.hoursLater && !shot.fakeClock) {
        await capture(context, file, shot)
        continue
      }
      // A clock is the whole context's, not one page's, so a shot that moves it gets a context of
      // its own, signed in with the same session; the shots after it keep the real time.
      const own = await newContext(device, theme, session)
      try {
        await capture(own, file, shot)
      } finally {
        await own.close()
      }
    }
  } finally {
    await context.close()
  }
}

async function newContext(device, theme, storageState) {
  const { prefix: _prefix, ...options } = DEVICES[device]
  // The region follows the browser's time zone: Amsterdam gives the gallery's kilometres, bar and
  // 24-hour clock whatever machine runs this.
  const context = await browser.newContext({
    ...options,
    colorScheme: theme,
    locale: 'en-GB',
    timezoneId: 'Europe/Amsterdam',
    storageState,
  })
  // The install offer would cover the phone screenshots.
  await context.addInitScript(() => {
    localStorage.setItem('garagestack-pwa-install-dismissed', 'never')
  })
  return context
}

async function capture(context, file, shot) {
  const page = await context.newPage()
  // A control that is not there fails the run instead of waiting for ever.
  page.setDefaultTimeout(30_000)
  try {
    if (shot.hoursLater || shot.fakeClock) {
      await context.clock.install({ time: Date.now() + (shot.hoursLater ?? 0) * HOUR_MS })
    }
    if (shot.noLiveUpdates) await page.route('**/hubs/**', (route) => route.abort())
    await page.goto(base + shot.path)
    await settled(page)
    let png
    try {
      if (shot.prepare) await shot.prepare(page)
      // A focused control scrolls the page a little on its way in; the gallery shows it from the
      // top.
      if (!shot.scrolled) {
        await page.evaluate(() => document.querySelector('.main-content')?.scrollTo({ top: 0 }))
      }
      const device = shotFiles(shot).find((candidate) => candidate.name === file).device
      png = await page.screenshot(shot.closeUp ? { clip: closeUpClip(device) } : {})
    } finally {
      // Undone even when the shot failed, so a signed-out gateway or an offline car is not left
      // behind for the shots after it.
      if (shot.after) await shot.after(page)
    }
    await writeFile(new URL(file, docs), await webp(page, png))
    console.log(`screenshots: ${file}`)
  } finally {
    await page.close()
  }
}

// Signs in with "Remember me", so the session outlasts the shots that move the clock a day or two
// ahead (hoursLater), then saves what every shot takes to the demo account: the theme, English,
// 30 days on the map and the statistics, the trip log on a month with trips in it, and a selected
// trip coloured against the speed limits.
async function signIn(context, theme) {
  const page = await context.newPage()
  try {
    await page.goto(`${base}/login`)
    await page.fill('#username', process.env.DEMO_USERNAME ?? 'demo')
    await page.fill('#password', process.env.DEMO_PASSWORD ?? 'demo')
    await page.locator('#remember-me').check()
    await Promise.all([page.waitForURL(`${base}/`), page.click('button[type="submit"]')])
    const last30 = { preset: 'last30', from: null, to: null }
    // The trip log opens on the current month, which early in a month holds hardly a trip yet:
    // the month as it was two weeks ago always has a fortnight of the demo car's drives.
    const fortnightAgo = new Date(Date.now() - 14 * 24 * 60 * 60 * 1000)
    const tripLogPeriod = { year: fortnightAgo.getFullYear(), month: fortnightAgo.getMonth() }
    await saveSettings(page, 'ui', {
      theme,
      locale: 'en',
      mapPeriod: last30,
      statsPeriod: last30,
      tripLogPeriod,
    })
    await saveSettings(page, 'map', { speedLimitOverlayEnabled: true })
  } finally {
    await page.close()
  }
}

// The manifest's install screenshots are copies of the gallery's, refreshed with them.
async function copyManifestShots(wanted) {
  for (const [shot, name] of Object.entries(MANIFEST)) {
    if (!wanted.some((candidate) => candidate.file === shot)) continue
    for (const device of ['desktop', 'mobile']) {
      await copyFile(
        new URL(`${device}-${shot}.webp`, docs),
        new URL(`screenshot-${device}-${name}.webp`, publicDir),
      )
    }
  }
}

// The browser encodes WebP itself, so the script needs no image library.
async function webp(page, png) {
  const dataUrl = await page.evaluate(
    async (source) => {
      const image = new Image()
      image.src = source
      await image.decode()
      const canvas = document.createElement('canvas')
      canvas.width = image.naturalWidth
      canvas.height = image.naturalHeight
      canvas.getContext('2d').drawImage(image, 0, 0)
      return canvas.toDataURL('image/webp', 0.85)
    },
    `data:image/png;base64,${png.toString('base64')}`,
  )
  return Buffer.from(dataUrl.slice(dataUrl.indexOf(',') + 1), 'base64')
}
