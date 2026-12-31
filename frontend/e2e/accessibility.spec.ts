import AxeBuilder from '@axe-core/playwright'
import type { Page } from '@playwright/test'
import { test, expect, open } from './fixtures'

const PAGES = [
  '/',
  '/statistics',
  '/map',
  '/trip-log',
  '/charge-history',
  '/planner',
  '/year-in-review',
  '/logs',
]

/**
 * What axe finds against WCAG 2.2 A and AA, one line per element. Only a real browser can measure
 * contrast and the size of what is tapped.
 */
async function problems(page: Page): Promise<string[]> {
  // A colour halfway through a fade is measured as it is at that moment. What repeats has no end.
  await page.evaluate(() =>
    Promise.allSettled(
      document
        .getAnimations()
        .filter((animation) => Number.isFinite(animation.effect?.getComputedTiming().endTime))
        .map((animation) => animation.finished),
    ),
  )
  const { violations } = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
    // It reads the counts and hints that are hidden from a screen reader as part of the label.
    .disableRules(['label-content-name-mismatch'])
    .analyze()
  return violations.flatMap((v) => v.nodes.map((n) => `${v.id}: ${n.target.join(' ')}`))
}

for (const theme of ['light', 'dark'] as const) {
  test.describe(`in ${theme}`, () => {
    test.use({
      contextOptions: { reducedMotion: 'reduce' },
      // Requests the service worker makes bypass Playwright's API mocks.
      serviceWorkers: 'block',
    })

    // The account's own theme goes before the browser's.
    test.beforeEach(async ({ page }) => {
      await page.route('**/api/settings', async (route) => {
        const response = await route.fetch()
        const settings = await response.json()
        await route.fulfill({
          response,
          json: { ...settings, ui: { ...settings.ui, theme } },
        })
      })
    })

    for (const path of PAGES)
      test(`${path} has no accessibility problems`, async ({ page }) => {
        await open(page, path)
        await expect(page.locator('html')).toHaveAttribute('data-theme', theme)
        expect(await problems(page)).toEqual([])
      })

    test('the settings have no accessibility problems', async ({ page }) => {
      await open(page, '/')
      await page.locator('.sidebar-settings-btn').click()
      await expect(page.getByRole('dialog')).toBeVisible()
      expect(await problems(page)).toEqual([])
    })
  })
}

test('the keyboard skips the menu and reaches the page', async ({ page }) => {
  await open(page, '/trip-log')
  await page.keyboard.press('Tab')
  await expect(page.locator('.skip-link')).toBeFocused()
  await page.keyboard.press('Enter')
  await expect(page.locator('#page')).toBeFocused()
})
