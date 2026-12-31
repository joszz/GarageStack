import { test, expect, open } from './fixtures'

// Service-worker-owned requests bypass Playwright's API mocks.
test.use({ serviceWorkers: 'block' })

// The installation's own themes come from a folder that nginx lists, which only the built image has.
test('lists the folder with extra themes, and answers a missing one as missing', async ({
  page,
}) => {
  const listing = await page.request.get('/themes/')
  expect(listing.headers()['content-type']).toContain('application/json')
  expect(listing.headers()['x-content-type-options']).toBe('nosniff')
  expect(await listing.json()).toEqual([])

  expect((await page.request.get('/themes/none.json')).status()).toBe(404)
  expect((await page.request.get('/themes/../index.html')).headers()['content-type']).toContain(
    'text/html',
  )
})

test('offers a theme from that folder and puts it on the page', async ({ page, cspViolations }) => {
  const sepia = {
    id: 'sepia',
    name: 'Sepia',
    author: 'e2e',
    base: 'light',
    tokens: { '--color-bg': '#f4ecd8' },
  }
  await page.route('**/themes/', (route) =>
    route.fulfill({ json: [{ name: 'sepia.json', type: 'file', size: 100 }] }),
  )
  await page.route('**/themes/sepia.json', (route) => route.fulfill({ json: sepia }))
  // Never saved to the account the other tests share.
  await page.route('**/api/settings/*', (route) => route.fulfill({ status: 204 }))
  await open(page, '/')
  await page.locator('.sidebar-settings-btn').click()
  await page.getByRole('button', { name: 'Sepia', exact: true }).click()

  await expect(page.locator('body')).toHaveCSS('background-color', 'rgb(244, 236, 216)')
  expect(cspViolations).toEqual([])
})

test('the New Year theme draws its sky behind the page and keeps within the policy', async ({
  page,
  cspViolations,
}) => {
  await page.route('**/api/settings', (route) =>
    route.fulfill({ json: { ui: { locale: 'en', theme: 'new-year' } } }),
  )
  await page.route('**/api/settings/*', (route) => route.fulfill({ status: 204 }))
  await open(page, '/')
  await page.locator('.fireworks-btn').click()

  await expect(page.locator('canvas.fireworks--front')).toBeVisible()
  // In front, but not in the way.
  await page.locator('.status-card', { hasText: /doors/i }).first().click()
  await expect(page.getByRole('dialog')).toBeVisible()
  expect(cspViolations).toEqual([])
})
