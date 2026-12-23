import { test, expect, DEMO_VIN } from './fixtures'

// Whoever a live trip link was sent to has no session. The session check every page starts with is
// answered 401, which must not send them to the login page: with OIDC auto-login that goes straight
// on to the identity provider.
test('opens a live trip link without signing in', async ({ page, browser }) => {
  const links = `/api/vehicles/${DEMO_VIN}/live-links`
  const response = await page.request.post(links, { data: { hours: 1 } })
  const { link, token } = (await response.json()) as { link: { id: number }; token: string }

  const context = await browser.newContext({ storageState: { cookies: [], origins: [] } })
  const visitor = await context.newPage()
  const signedOut = visitor.waitForResponse('**/api/auth/logout')
  await visitor.goto(`/live#${token}`)
  // Where the page ends up is settled once the 401 has been dealt with.
  await signedOut
  await visitor.waitForLoadState('networkidle')

  await expect(visitor).toHaveURL(/\/live#/)
  await expect(visitor.locator('.live-trip__status')).toContainText(/until \d/)

  await context.close()
  await page.request.delete(`${links}/${link.id}`)
})
