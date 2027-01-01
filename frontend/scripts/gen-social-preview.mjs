// Draws .github/social-preview.png, the picture a chat or a forum shows beside a link to the
// repository: the mark, the wordmark and the website's headline. Run it after a change to the logo
// or its colours (Playwright's Chromium, once: `pnpm exec playwright install chromium`):
//
//   node scripts/gen-social-preview.mjs
//
// Then commit the file and upload it on GitHub (Settings, General, Social preview), which only
// takes it by hand. The wordmark is set in the system's own font, so run it on Windows to get the
// same picture again.
import { readFile, writeFile } from 'node:fs/promises'
import { fileURLToPath } from 'node:url'
import { chromium } from '@playwright/test'
import { MARK_INK, MARK_INK_VIEW_BOX, markSvgBody } from '../src/utils/brandMark.ts'

const OUTPUT = fileURLToPath(new URL('../../.github/social-preview.png', import.meta.url))

/** What GitHub asks for. Some apps cut it to a square, so everything stays within the middle 640. */
const SIZE = { width: 1280, height: 640 }
const MARK_HEIGHT = 180

// The app's own stylesheets, for the dark theme's colours and the wordmark.
const stylesheet = (name) =>
  readFile(new URL(`../src/assets/${name}`, import.meta.url), { encoding: 'utf8' })
const styles = await Promise.all(['main.css', 'brand.css'].map(stylesheet))

const layout = `
  body {
    display: flex;
    flex-direction: column;
    align-items: center;
    justify-content: center;
    box-sizing: border-box;
    margin: 0;
  }
  svg { overflow: visible; }
  .brand-logo__name { margin-top: 62px; font-size: 96px; line-height: 1; }
  p { margin: 34px 0 0; font-size: 38px; line-height: normal; color: var(--color-text-muted); }
  footer { position: fixed; inset: auto 0 0; height: 12px; background: var(--brand-tile); }
`
const html = `<!doctype html>
<style>${[...styles, layout].join('\n')}</style>
<body>
  <svg width="${(MARK_HEIGHT * MARK_INK.width) / MARK_INK.height}" height="${MARK_HEIGHT}" viewBox="${MARK_INK_VIEW_BOX}">
    ${markSvgBody('var(--brand-mark)', 'var(--brand-route)')}
  </svg>
  <div class="brand-logo__name">Garage<span class="brand-logo__accent">Stack</span></div>
  <p>Your MG, on your own server.</p>
  <footer></footer>
</body>`

const browser = await chromium.launch()
try {
  const page = await browser.newPage({ viewport: SIZE })
  await page.setContent(html)
  await writeFile(OUTPUT, await page.screenshot())
  console.log(`Written: ${OUTPUT}`)
} finally {
  await browser.close()
}
