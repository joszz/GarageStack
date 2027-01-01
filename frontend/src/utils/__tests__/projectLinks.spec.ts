import { existsSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import {
  AUTHENTICATION_URL,
  KOFI_URL,
  REPOSITORY_URL,
  SPONSORS_URL,
  TROUBLESHOOTING_URL,
} from '../projectLinks'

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

  // A donation sent to an account that was renamed in one place only would go astray. The website
  // has the two links as well.
  it('donates to the accounts GitHub shows, in the app and on the website', () => {
    const read = (path: string) => readFileSync(resolve(process.cwd(), '..', path), 'utf8')
    const funding = read('.github/FUNDING.yml')
    const sponsors = /^github: \[(\S+)\]/m.exec(funding)?.[1]
    const kofi = /^ko_fi: (\S+)/m.exec(funding)?.[1]

    expect(SPONSORS_URL).toBe(`https://github.com/sponsors/${sponsors}`)
    expect(KOFI_URL).toBe(`https://ko-fi.com/${kofi}`)
    for (const page of ['site/index.html', 'site/support.html']) {
      expect(read(page)).toContain(`href="${SPONSORS_URL}"`)
      expect(read(page)).toContain(`href="${KOFI_URL}"`)
    }
  })
})
