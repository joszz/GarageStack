import { describe, expect, it } from 'vitest'
import { carConnectionState, menuConnectionState } from '../carConnection'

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

describe('menuConnectionState', () => {
  it('shows the car while the server answers', () => {
    expect(menuConnectionState('online', true)).toBe('online')
    expect(menuConnectionState('signedOut', true)).toBe('signedOut')
  })

  // Without the server nothing new arrives, so the car's last state is not the news.
  it('puts a missing server before anything the car or gateway last said', () => {
    expect(menuConnectionState('online', false)).toBe('noServer')
    expect(menuConnectionState('signedOut', false)).toBe('noServer')
    expect(menuConnectionState('unknown', false)).toBe('noServer')
  })
})
