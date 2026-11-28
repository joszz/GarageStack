import { describe, expect, it } from 'vitest'
import { carConnectionState } from '../carConnection'

describe('carConnectionState', () => {
  it('follows the car while the gateway is signed in', () => {
    expect(carConnectionState(true, false)).toBe('online')
    expect(carConnectionState(false, false)).toBe('offline')
    expect(carConnectionState(null, false)).toBe('unknown')
  })

  // No car sends anything while the gateway cannot sign in to MG: that is the news.
  it('puts a failed MG sign-in before what the car last said', () => {
    expect(carConnectionState(true, true)).toBe('signedOut')
    expect(carConnectionState(null, true)).toBe('signedOut')
  })
})
