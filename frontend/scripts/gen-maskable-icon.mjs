import { Resvg } from '@resvg/resvg-js'
import { writeFileSync } from 'fs'
import { fileURLToPath } from 'url'
import { dirname, join } from 'path'
import { BRAND_COLORS, MARK_INK, markSvgBody } from '../src/utils/brandMark.ts'

const __dirname = dirname(fileURLToPath(import.meta.url))

// The shortcut icons keep the dark app background with a blue glyph.
const BG = '#0f1117'
const FG = '#3b82f6'

// Places the mark, `scale` times its own size, with its ink in the middle of a 64-unit box.
function placedMark(scale, gColor, sColor) {
  const cx = MARK_INK.x + MARK_INK.width / 2
  const cy = MARK_INK.y + MARK_INK.height / 2
  return `<g transform="translate(32 32) scale(${scale}) translate(${-cx} ${-cy})">${markSvgBody(gColor, sColor)}</g>`
}

// The favicon: the mark on a rounded blue tile. Written as public/logo.svg, which the browser tab,
// the website and the sign-in page show. `busy` gives the loading favicon its amber tile.
function buildTileSvg(busy = false) {
  const tile = busy ? BRAND_COLORS.tileBusy : BRAND_COLORS.tile
  const route = busy ? BRAND_COLORS.routeOnBusyTile : BRAND_COLORS.routeOnTile
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64"><rect width="64" height="64" rx="14" fill="${tile}"/>${placedMark(1, BRAND_COLORS.onTile, route)}</svg>\n`
}

// App icons: full-bleed blue, purpose "any maskable" in the manifest. Android's adaptive icon
// keeps only a circle with a radius of 40% of the icon; the mark's farthest point (the top dot) is
// 32 units from the centre, so 0.76 keeps it inside with a little room. All app icons, maskable or
// not, use this one layout so they look the same whichever one the OS or browser picks.
function buildIconSvg() {
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64"><rect width="64" height="64" fill="${BRAND_COLORS.tile}"/>${placedMark(0.76, BRAND_COLORS.onTile, BRAND_COLORS.routeOnTile)}</svg>`
}

// Android draws a notification badge from its alpha channel alone, tinting it to suit the status
// bar, so an opaque icon shows as a solid square. The badge is therefore the mark alone, all white
// on transparency, 90% of the badge wide.
function buildBadgeSvg() {
  const scale = (64 * 0.9) / MARK_INK.width
  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64">${placedMark(scale, '#ffffff', '#ffffff')}</svg>`
}

// A .ico file holding PNG images, which every browser since IE 11 reads.
function buildIco(pngs) {
  const header = Buffer.alloc(6 + 16 * pngs.length)
  header.writeUInt16LE(1, 2)
  header.writeUInt16LE(pngs.length, 4)
  let offset = header.length
  pngs.forEach(({ size, png }, i) => {
    const entry = 6 + 16 * i
    header.writeUInt8(size % 256, entry)
    header.writeUInt8(size % 256, entry + 1)
    header.writeUInt16LE(1, entry + 4)
    header.writeUInt16LE(32, entry + 6)
    header.writeUInt32LE(png.length, entry + 8)
    header.writeUInt32LE(offset, entry + 12)
    offset += png.length
  })
  return Buffer.concat([header, ...pngs.map(({ png }) => png)])
}

// Scales the icon path to fill ~72% of the canvas, then centres it.
// vbW/vbH are the dimensions of the box the FA path is drawn in, and vbX/vbY its top left corner,
// for the few icons whose path reaches outside their nominal viewBox.
function buildShortcutSvg(size, iconPath, vbW, vbH, vbX = 0, vbY = 0) {
  const available = size * 0.72
  const scale = Math.min(available / vbW, available / vbH)
  const scaledW = vbW * scale
  const scaledH = vbH * scale
  const tx = ((size - scaledW) / 2 - vbX * scale).toFixed(2)
  const ty = ((size - scaledH) / 2 - vbY * scale).toFixed(2)

  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${size} ${size}">
  <rect width="${size}" height="${size}" fill="${BG}"/>
  <path transform="translate(${tx},${ty}) scale(${scale.toFixed(4)})" fill="${FG}"
    d="${iconPath}"/>
</svg>`
}

// FA location-dot: viewBox 0 0 384 512
const mapIconPath =
  'M215.7 499.2C267 435 384 279.4 384 192C384 86 298 0 192 0S0 86 0 192c0 87.4 117 243 168.3 307.2c12.3 15.3 35.1 15.3 47.4 0zM192 128a64 64 0 1 1 0 128 64 64 0 1 1 0-128z'

// FA chart-column (vertical bars): viewBox 0 0 448 512
const statsIconPath =
  'M160 80c0-26.5 21.5-48 48-48h32c26.5 0 48 21.5 48 48V432c0 26.5-21.5 48-48 48H208c-26.5 0-48-21.5-48-48V80zM0 272c0-26.5 21.5-48 48-48H80c26.5 0 48 21.5 48 48V432c0 26.5-21.5 48-48 48H48c-26.5 0-48-21.5-48-48V272zM368 96h32c26.5 0 48 21.5 48 48V432c0 26.5-21.5 48-48 48H368c-26.5 0-48-21.5-48-48V144c0-26.5 21.5-48 48-48z'

// FA book: viewBox 0 0 448 512
const tripLogIconPath =
  'M384 512L96 512c-53 0-96-43-96-96L0 96C0 43 43 0 96 0L400 0c26.5 0 48 21.5 48 48l0 288c0 20.9-13.4 38.7-32 45.3l0 66.7c17.7 0 32 14.3 32 32s-14.3 32-32 32l-32 0zM96 384c-17.7 0-32 14.3-32 32s14.3 32 32 32l256 0 0-64-256 0zm32-232c0 13.3 10.7 24 24 24l176 0c13.3 0 24-10.7 24-24s-10.7-24-24-24l-176 0c-13.3 0-24 10.7-24 24zm24 72c-13.3 0-24 10.7-24 24s10.7 24 24 24l176 0c13.3 0 24-10.7 24-24s-10.7-24-24-24l-176 0z'

// FA calendar-days: viewBox 0 0 448 512
const climateIconPath =
  'M128 0c17.7 0 32 14.3 32 32l0 32 128 0 0-32c0-17.7 14.3-32 32-32s32 14.3 32 32l0 32 32 0c35.3 0 64 28.7 64 64l0 288c0 35.3-28.7 64-64 64L64 480c-35.3 0-64-28.7-64-64L0 128C0 92.7 28.7 64 64 64l32 0 0-32c0-17.7 14.3-32 32-32zM64 240l0 32c0 8.8 7.2 16 16 16l32 0c8.8 0 16-7.2 16-16l0-32c0-8.8-7.2-16-16-16l-32 0c-8.8 0-16 7.2-16 16zm128 0l0 32c0 8.8 7.2 16 16 16l32 0c8.8 0 16-7.2 16-16l0-32c0-8.8-7.2-16-16-16l-32 0c-8.8 0-16 7.2-16 16zm144-16c-8.8 0-16 7.2-16 16l0 32c0 8.8 7.2 16 16 16l32 0c8.8 0 16-7.2 16-16l0-32c0-8.8-7.2-16-16-16l-32 0zM64 368l0 32c0 8.8 7.2 16 16 16l32 0c8.8 0 16-7.2 16-16l0-32c0-8.8-7.2-16-16-16l-32 0c-8.8 0-16 7.2-16 16zm144-16c-8.8 0-16 7.2-16 16l0 32c0 8.8 7.2 16 16 16l32 0c8.8 0 16-7.2 16-16l0-32c0-8.8-7.2-16-16-16l-32 0zm112 16l0 32c0 8.8 7.2 16 16 16l32 0c8.8 0 16-7.2 16-16l0-32c0-8.8-7.2-16-16-16l-32 0c-8.8 0-16 7.2-16 16z'

// FA screwdriver-wrench: viewBox 0 0 576 512
const maintenanceIconPath =
  'M70.8-6.7c5.4-5.4 13.8-6.2 20.2-2L209.9 70.5c8.9 5.9 14.2 15.9 14.2 26.6l0 49.6 90.8 90.8c33.3-15 73.9-8.9 101.2 18.5L542.2 382.1c18.7 18.7 18.7 49.1 0 67.9l-60.1 60.1c-18.7 18.7-49.1 18.7-67.9 0L288.1 384c-27.4-27.4-33.5-67.9-18.5-101.2l-90.8-90.8-49.6 0c-10.7 0-20.7-5.3-26.6-14.2L23.4 58.9c-4.2-6.3-3.4-14.8 2-20.2L70.8-6.7zm145 303.5c-6.3 36.9 2.3 75.9 26.2 107.2l-94.9 95c-28.1 28.1-73.7 28.1-101.8 0s-28.1-73.7 0-101.8l135.4-135.5 35.2 35.1zM384.1 0c20.1 0 39.4 3.7 57.1 10.5 10 3.8 11.8 16.5 4.3 24.1L388.8 91.3c-3 3-4.7 7.1-4.7 11.3l0 41.4c0 8.8 7.2 16 16 16l41.4 0c4.2 0 8.3-1.7 11.3-4.7l56.7-56.7c7.6-7.5 20.3-5.7 24.1 4.3 6.8 17.7 10.5 37 10.5 57.1 0 43.2-17.2 82.3-45 111.1l-49.1-49.1c-33.1-33-78.5-45.7-121.1-38.4l-56.8-56.8 0-29.7-.2-5c-.8-12.4-4.4-24.3-10.5-34.9 29.4-35 73.4-57.2 122.7-57.3z'

// FA file-lines: viewBox 0 0 384 512
const logsIconPath =
  'M0 64C0 28.7 28.7 0 64 0L213.5 0c17 0 33.3 6.7 45.3 18.7L365.3 125.3c12 12 18.7 28.3 18.7 45.3L384 448c0 35.3-28.7 64-64 64L64 512c-35.3 0-64-28.7-64-64L0 64zm208-5.5l0 93.5c0 13.3 10.7 24 24 24L325.5 176 208 58.5zM120 256c-13.3 0-24 10.7-24 24s10.7 24 24 24l144 0c13.3 0 24-10.7 24-24s-10.7-24-24-24l-144 0zm0 96c-13.3 0-24 10.7-24 24s10.7 24 24 24l144 0c13.3 0 24-10.7 24-24s-10.7-24-24-24l-144 0z'

// FA plug-circle-bolt: viewBox 0 0 640 512, but the path spans x 64-640 and y -32-544
const chargeHistoryIconPath =
  'M192-32c17.7 0 32 14.3 32 32l0 96 128 0 0-96c0-17.7 14.3-32 32-32s32 14.3 32 32l0 96 64 0c17.7 0 32 14.3 32 32s-14.3 32-32 32l0 48.7c-98.6 8.1-176 90.7-176 191.3 0 27.3 5.7 53.3 16 76.9l0 3.1c0 17.7-14.3 32-32 32s-32-14.3-32-32l0-66.7C165.2 398.1 96 319.1 96 224l0-64c-17.7 0-32-14.3-32-32S78.3 96 96 96l64 0 0-96c0-17.7 14.3-32 32-32zM352 400a144 144 0 1 1 288 0 144 144 0 1 1 -288 0zm177.4-77c-5.8-4.2-13.8-4-19.4 .5l-80 64c-5.3 4.2-7.4 11.4-5.1 17.8S433.2 416 440 416l32.9 0-15.9 42.4c-2.5 6.7-.2 14.3 5.6 18.6s13.8 4 19.4-.5l80-64c5.3-4.2 7.4-11.4 5.1-17.8S558.8 384 552 384l-32.9 0 15.9-42.4c2.5-6.7 .2-14.3-5.6-18.6z'

function render(svg, size, background = BG) {
  const resvg = new Resvg(svg, {
    fitTo: { mode: 'width', value: size },
    ...(background ? { background } : {}),
  })
  return resvg.render().asPng()
}

function write(filePath, svg, size, background = BG) {
  writeFileSync(filePath, render(svg, size, background))
  console.log(`Written: ${filePath}`)
}

function writeText(filePath, text) {
  writeFileSync(filePath, text)
  console.log(`Written: ${filePath}`)
}

const pub = join(__dirname, '..', 'public')

// Favicons: the SVG for every browser that takes one, the loading one useFavicon swaps in, and
// a .ico with the sizes a tab, a bookmark and a Windows shortcut ask for.
writeText(join(pub, 'logo.svg'), buildTileSvg())
writeText(join(pub, 'favicon-loading.svg'), buildTileSvg(true))
writeFileSync(
  join(pub, 'favicon.ico'),
  buildIco([16, 32, 48].map((size) => ({ size, png: render(buildTileSvg(), size, null) }))),
)
console.log(`Written: ${join(pub, 'favicon.ico')}`)

// App icons
write(join(pub, 'pwa-64x64.png'), buildIconSvg(), 64)
write(join(pub, 'pwa-192x192.png'), buildIconSvg(), 192)
write(join(pub, 'pwa-512x512.png'), buildIconSvg(), 512)
write(join(pub, 'apple-touch-icon-180x180.png'), buildIconSvg(), 180)

// Shortcut icons
write(join(pub, 'shortcut-map-96x96.png'), buildShortcutSvg(96, mapIconPath, 384, 512), 96)
write(join(pub, 'shortcut-stats-96x96.png'), buildShortcutSvg(96, statsIconPath, 448, 512), 96)
write(join(pub, 'shortcut-trip-log-96x96.png'), buildShortcutSvg(96, tripLogIconPath, 448, 512), 96)
write(
  join(pub, 'shortcut-charge-history-96x96.png'),
  buildShortcutSvg(96, chargeHistoryIconPath, 576, 576, 64, -32),
  96,
)
write(join(pub, 'shortcut-climate-96x96.png'), buildShortcutSvg(96, climateIconPath, 448, 512), 96)
write(
  join(pub, 'shortcut-maintenance-96x96.png'),
  buildShortcutSvg(96, maintenanceIconPath, 576, 512),
  96,
)
write(join(pub, 'shortcut-logs-96x96.png'), buildShortcutSvg(96, logsIconPath, 384, 512), 96)

// Notification badge: transparent, so Android can draw its shape (96px is Android's badge size)
write(join(pub, 'badge-96x96.png'), buildBadgeSvg(), 96, null)
