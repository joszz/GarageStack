import { existsSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { REPOSITORY_URL, TROUBLESHOOTING_URL } from '../projectLinks'

describe('projectLinks', () => {
  // The app links to the guide on GitHub: a renamed or moved file would break that link unseen.
  it('points the troubleshooting link at a file the repository has', () => {
    const inRepository = TROUBLESHOOTING_URL.replace(`${REPOSITORY_URL}/blob/main/`, '')

    expect(inRepository).not.toBe(TROUBLESHOOTING_URL)
    expect(existsSync(resolve(process.cwd(), '..', inRepository))).toBe(true)
  })
})
