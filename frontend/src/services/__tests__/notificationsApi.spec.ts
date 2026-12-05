import { describe, it, expect, afterEach, vi } from 'vitest'
import { notificationsApi } from '@/services/notificationsApi'
import { makeResponse, type FetchSpy } from './fetchStub'

describe('notificationsApi bulk actions', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  function stub() {
    const fetchSpy = vi.fn<FetchSpy>().mockResolvedValue(makeResponse(200))
    vi.stubGlobal('fetch', fetchSpy)
    return fetchSpy
  }

  it('acts on every notification without a car, at the same addresses as always', async () => {
    const fetchSpy = stub()

    await notificationsApi.archiveAll()
    await notificationsApi.deleteAll()

    expect(fetchSpy.mock.calls.map(([url, options]) => [url, options!.method])).toEqual([
      ['/api/notifications/archive-all', 'PATCH'],
      ['/api/notifications', 'DELETE'],
    ])
  })

  it('names the car when the bell shows one', async () => {
    const fetchSpy = stub()

    await notificationsApi.archiveAll(2)
    await notificationsApi.deleteAll(2)

    expect(fetchSpy.mock.calls.map(([url]) => url)).toEqual([
      '/api/notifications/archive-all?vehicleId=2',
      '/api/notifications?vehicleId=2',
    ])
  })
})
