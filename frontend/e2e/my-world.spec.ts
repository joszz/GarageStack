import { expect, test } from './fixtures'

// What only a real browser does: drawing the pictures inside the stamps under the page's policy,
// and making a photo small before it is sent.

test('stamps the towns in the passport, with their pictures and photos within the policy', async ({
  page,
  cspViolations,
}) => {
  await page.goto('/my-world#passport')
  await page.getByRole('button', { name: /^Haarlem, visited/ }).click()
  await expect(page.getByRole('heading', { name: 'Haarlem' })).toBeVisible()

  // A picture made here, larger than the server takes: 3000 pixels wide.
  const picture = await page.evaluate(async () => {
    const canvas = document.createElement('canvas')
    canvas.width = 3000
    canvas.height = 2000
    const context = canvas.getContext('2d')!
    for (let x = 0; x < 3000; x += 10) {
      context.fillStyle = `hsl(${x % 360} 80% 50%)`
      context.fillRect(x, 0, 10, 2000)
    }
    return canvas.toDataURL('image/png').split(',')[1]!
  })
  await page.locator('.town-detail input[type="file"]').setInputFiles({
    name: 'haarlem.png',
    mimeType: 'image/png',
    buffer: Buffer.from(picture, 'base64'),
  })
  const photo = page.getByRole('img', { name: 'Your photo of Haarlem' })
  await expect(photo).toBeVisible()
  await expect.poll(() => photo.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBe(1400)

  // Left as it was found: the demo is shared by every test.
  await page.getByRole('button', { name: 'Remove photo' }).click()
  await expect(photo).toBeHidden()
  expect(cspViolations).toEqual([])
})

test('opens a stamp from the album', async ({ page, cspViolations }) => {
  await page.goto('/my-world#album')
  await page.getByRole('button', { name: 'Stamp: First beach of the year' }).click()

  const dialog = page.getByRole('dialog', { name: 'Stamp' })
  await expect(dialog.getByLabel('Title')).toHaveValue('First beach of the year')
  await expect(dialog.getByRole('radio', { name: 'Coast' })).toBeChecked()
  expect(cspViolations).toEqual([])
})
