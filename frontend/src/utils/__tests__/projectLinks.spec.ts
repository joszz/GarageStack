import { existsSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { AUTHENTICATION_URL, REPOSITORY_URL, TROUBLESHOOTING_URL } from '../projectLinks'

describe('projectLinks', () => {
  // The app links to the guides on GitHub: a renamed or moved file would break a link unseen.
  it.each([
    ['troubleshooting', TROUBLESHOOTING_URL],
    ['authentication', AUTHENTICATION_URL],
  ])('points the %s link at a file the repository has', (_, url) => {
    const inRepository = url.replace(`${REPOSITORY_URL}/blob/main/`, '')

    expect(inRepository).not.toBe(url)
    expect(existsSync(resolve(process.cwd(), '..', inRepository))).toBe(true)
  })
})
