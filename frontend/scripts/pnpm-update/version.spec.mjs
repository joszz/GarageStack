import { describe, it, expect } from 'vitest'
import { newestRelease, replaceOnce } from './version.mjs'

const now = new Date('2026-12-31T06:00:00Z')

/** A registry answer from version to publish time; `deprecated` lists the withdrawn ones. */
const registry = (time, deprecated = []) => ({
  time,
  versions: Object.fromEntries(
    Object.keys(time).map((version) => [
      version,
      deprecated.includes(version) ? { deprecated: 'broken' } : {},
    ]),
  ),
})

describe('newestRelease', () => {
  it('takes the newest release, by number rather than by text', () => {
    const releases = registry({
      '12.9.0': '2026-10-01T00:00:00Z',
      '12.10.0': '2026-10-08T00:00:00Z',
      '12.10.1': '2026-10-09T00:00:00Z',
    })
    expect(newestRelease(releases, '12.8.0', now)).toBe('12.10.1')
  })

  it('leaves a release alone until it is three days old', () => {
    const releases = registry({
      '12.30.0': '2026-12-16T00:00:00Z',
      '12.31.0': '2026-12-28T06:00:00Z',
      '12.32.0': '2026-12-28T06:00:01Z',
    })
    expect(newestRelease(releases, '12.28.0', now)).toBe('12.31.0')
  })

  it('skips other majors, previews and deprecated releases', () => {
    const releases = registry(
      {
        '11.40.0': '2026-12-01T00:00:00Z',
        '12.29.0': '2026-12-01T00:00:00Z',
        '12.30.0': '2026-12-02T00:00:00Z',
        '12.31.0-rc.1': '2026-12-03T00:00:00Z',
        '13.0.0': '2026-12-04T00:00:00Z',
      },
      ['12.30.0'],
    )
    expect(newestRelease(releases, '12.28.0', now)).toBe('12.29.0')
  })

  it('never goes back to an older release', () => {
    const releases = registry({
      '12.30.1': '2026-12-17T00:00:00Z',
      '12.31.0': '2026-12-25T00:00:00Z',
    })
    expect(newestRelease(releases, '12.31.0', now)).toBeNull()
  })
})

describe('replaceOnce', () => {
  it('changes the only match and leaves the rest as it was', () => {
    expect(replaceOnce('a: 1\r\nb: 2\r\n', /b: \d/, 'b: 3')).toBe('a: 1\r\nb: 3\r\n')
  })

  it('fails when the text to change is gone or there twice', () => {
    expect(() => replaceOnce('a: 1', /b: \d/, 'b: 3')).toThrow('found it 0 times')
    expect(() => replaceOnce('b: 1, b: 2', /b: \d/, 'b: 3')).toThrow('found it 2 times')
  })
})
