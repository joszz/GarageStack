import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { flushPromises, mount } from '@vue/test-utils'
import { ApiError } from '@/services/apiCore'
import { liveTripApi, liveTripUrl, type LiveTrip } from '@/services/liveTripApi'
import { LIVE_TRIP_POLL_MS, useLiveTrip } from '../useLiveTrip'

function driving(lat: number, trail: [number, number][] = []): LiveTrip {
  return {
    state: 'driving',
    expiresAt: '2026-12-22T20:00:00Z',
    position: {
      latitude: lat,
      longitude: 5,
      speedKmh: 80,
      heading: 90,
      recordedAt: '2026-12-22T18:00:00Z',
    },
    trail: trail.map(([latitude, longitude]) => ({ latitude, longitude })),
  }
}

function mountLive(token: string) {
  let live!: ReturnType<typeof useLiveTrip>
  const wrapper = mount(
    defineComponent({
      setup() {
        live = useLiveTrip(token)
        return () => h('div')
      },
    }),
  )
  return { wrapper, live }
}

beforeEach(() => {
  vi.useFakeTimers()
})

afterEach(() => {
  vi.useRealTimers()
  vi.restoreAllMocks()
})

describe('useLiveTrip', () => {
  it('asks with the token, again after a while, and grows the route as the car moves', async () => {
    const read = vi
      .spyOn(liveTripApi, 'read')
      .mockResolvedValueOnce(driving(52, [[51.9, 5]]))
      .mockResolvedValueOnce(driving(52.1, [[51.9, 5]]))
    const { live } = mountLive('secret')
    await flushPromises()

    expect(read).toHaveBeenCalledWith('secret')
    expect(live.route.value).toEqual([
      [51.9, 5],
      [52, 5],
    ])

    await vi.advanceTimersByTimeAsync(LIVE_TRIP_POLL_MS)
    expect(read).toHaveBeenCalledTimes(2)
    expect(live.route.value[live.route.value.length - 1]).toEqual([52.1, 5])
    expect(live.route.value).toHaveLength(3)
  })

  it('stops asking once the drive has ended', async () => {
    const read = vi
      .spyOn(liveTripApi, 'read')
      .mockResolvedValue({ state: 'ended', expiresAt: '', position: null, trail: [] })
    const { live } = mountLive('secret')
    await flushPromises()
    await vi.advanceTimersByTimeAsync(LIVE_TRIP_POLL_MS * 3)

    expect(read).toHaveBeenCalledOnce()
    expect(live.trip.value?.state).toBe('ended')
  })

  it('says an unknown link is unknown, and keeps trying a server it cannot reach', async () => {
    vi.spyOn(liveTripApi, 'read').mockRejectedValue(new ApiError(404, '/api/live'))
    const gone = mountLive('gone').live
    await flushPromises()
    expect(gone.problem.value).toBe('unknown')

    const read = vi.spyOn(liveTripApi, 'read').mockRejectedValue(new TypeError('offline'))
    read.mockClear()
    const { live } = mountLive('secret')
    await flushPromises()
    expect(live.problem.value).toBe('unreachable')
    await vi.advanceTimersByTimeAsync(LIVE_TRIP_POLL_MS)
    expect(read).toHaveBeenCalledTimes(2)
  })

  it('asks nothing without a token', async () => {
    const read = vi.spyOn(liveTripApi, 'read')
    const { live } = mountLive('')
    await flushPromises()
    expect(read).not.toHaveBeenCalled()
    expect(live.problem.value).toBe('unknown')
  })

  it('stops asking when the page closes', async () => {
    const read = vi.spyOn(liveTripApi, 'read').mockResolvedValue(driving(52))
    const { wrapper } = mountLive('secret')
    await flushPromises()
    wrapper.unmount()
    await vi.advanceTimersByTimeAsync(LIVE_TRIP_POLL_MS * 2)
    expect(read).toHaveBeenCalledOnce()
  })
})

describe('liveTripUrl', () => {
  it('puts the token after the #, which no server sees', () => {
    expect(liveTripUrl('abc', 'https://car.example')).toBe('https://car.example/live#abc')
  })
})
