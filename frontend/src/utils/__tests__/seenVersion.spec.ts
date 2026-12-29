import { beforeEach, describe, expect, it } from 'vitest'
import { isUnseenVersion, markVersionSeen } from '../seenVersion'

describe('seenVersion', () => {
  beforeEach(() => localStorage.clear())

  it('starts a new browser from the version it finds', () => {
    expect(isUnseenVersion('v0.45.1')).toBe(false)
    expect(isUnseenVersion('v0.45.2')).toBe(true)
  })

  it('is news until it has been seen', () => {
    markVersionSeen('v0.9.9')
    expect(isUnseenVersion('v0.10.0')).toBe(true)
    expect(isUnseenVersion('v0.10.0')).toBe(true)

    markVersionSeen('v0.10.0')
    expect(isUnseenVersion('v0.10.0')).toBe(false)
  })

  it('takes an older version for no news', () => {
    markVersionSeen('v0.45.2')
    expect(isUnseenVersion('v0.44.9')).toBe(false)
  })

  it('passes over a preview build, and marks the release that follows it', () => {
    markVersionSeen('v0.45.1')
    expect(isUnseenVersion('v0.45.2-preview.0.4')).toBe(false)
    markVersionSeen('v0.45.2-preview.0.4')
    expect(isUnseenVersion('v0.45.10-preview.0.4')).toBe(false)
    // Nor for the version its first digits spell: v0.45.2 here.
    expect(isUnseenVersion('v0.45.21-preview.0.4')).toBe(false)
    expect(isUnseenVersion('v0.45.2+abc123')).toBe(true)
  })

  it('leaves a build without a version alone', () => {
    markVersionSeen('v0.45.0')
    expect(isUnseenVersion(null)).toBe(false)
    expect(isUnseenVersion('nightly')).toBe(false)
    markVersionSeen(null)
    expect(isUnseenVersion('v0.45.1')).toBe(true)
  })
})
