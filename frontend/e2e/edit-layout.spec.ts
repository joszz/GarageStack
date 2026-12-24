import { test, expect, open } from './fixtures'

test.use({
  viewport: { width: 390, height: 844 },
  isMobile: true,
  hasTouch: true,
  // Requests the service worker makes bypass Playwright's API mocks.
  serviceWorkers: 'block',
})

// The editor's bar sits in the body, outside the app's layout, so only a browser shows whether it
// knows how much of the screen the bottom bar takes.
test('keeps the layout editor bar clear of the bottom bar', async ({ page, browserName }) => {
  test.skip(browserName !== 'chromium', 'Touch gestures use Chrome DevTools Protocol')
  await page.route('**/api/settings', async (route) => {
    const response = await route.fetch()
    const settings = await response.json()
    await route.fulfill({
      response,
      json: { ...settings, ui: { ...settings.ui, phoneNavigation: 'bar' } },
    })
  })
  await open(page, '/')
  const nav = page.locator('.bottom-nav')
  await expect(nav).toBeVisible()

  // A long press on a card opens the editor.
  const card = (await page.locator('.overview-row.long-press-cards > *').first().boundingBox())!
  const client = await page.context().newCDPSession(page)
  await client.send('Input.dispatchTouchEvent', {
    type: 'touchStart',
    touchPoints: [{ x: card.x + card.width / 2, y: card.y + card.height / 2 }],
  })
  const bar = page.locator('.edit-mode-bar')
  await expect(bar).toBeVisible()
  await client.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] })
  await client.detach()
  await expect(bar).toHaveCSS('transform', 'none')

  const barBox = (await bar.boundingBox())!
  const navBox = (await nav.boundingBox())!
  expect(barBox.y + barBox.height).toBeLessThanOrEqual(navBox.y)

  await bar.getByRole('button', { name: 'Done' }).tap()
  await expect(bar).toBeHidden()
})
