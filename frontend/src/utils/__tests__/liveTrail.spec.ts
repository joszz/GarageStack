import { describe, it, expect } from 'vitest'
import { MAX_LIVE_POSITIONS, followTrail, withLivePositions } from '@/utils/liveTrail'
import { trip } from '@/services/__tests__/tripFixtures'
import type { TripPoint } from '@/services/vehicleApi'

// A reading on the road, 7 km into the trip, the given minutes after 15:06 UTC.
function onTheRoad(minutes: number, latitude: number, longitude = 6.17) {
  return {
    recordedAt: new Date(Date.parse('2026-09-24T15:06:00.000Z') + minutes * 60_000).toISOString(),
    latitude,
    longitude,
    speed: 60,
    currentJourneyDistance: 7,
  }
}

describe('followTrail', () => {
  it('adds each new position the car reports on its trip', () => {
    const first = followTrail([], onTheRoad(1, 52.25))
    const second = followTrail(first, onTheRoad(2, 52.24))

    expect(second.map((point) => point.latitude)).toEqual([52.25, 52.24])
    expect(second[1]).toEqual({
      recordedAt: '2026-09-24T15:08:00.000Z',
      latitude: 52.24,
      longitude: 6.17,
      speed: 60,
    })
  })

  it('keeps the same trail for the same position again', () => {
    const trail = followTrail([], onTheRoad(1, 52.25))

    expect(followTrail(trail, onTheRoad(2, 52.25))).toBe(trail)
  })

  it('starts afresh once the car has parked or reports no position', () => {
    const trail = followTrail([], onTheRoad(1, 52.25))

    expect(followTrail(trail, { ...onTheRoad(2, 52.24), currentJourneyDistance: 0 })).toEqual([])
    expect(followTrail(trail, { ...onTheRoad(2, 52.24), latitude: null })).toEqual([])
    expect(followTrail(trail, null)).toEqual([])
  })

  it('keeps an empty trail as it is while the car is parked', () => {
    const empty: TripPoint[] = []

    expect(followTrail(empty, { ...onTheRoad(1, 52.25), currentJourneyDistance: 0 })).toBe(empty)
  })

  it('drops the oldest positions past its limit', () => {
    let trail: readonly TripPoint[] = []
    for (let i = 0; i <= MAX_LIVE_POSITIONS; i++)
      trail = followTrail(trail, onTheRoad(i, 52 + i / 1e4))

    expect(trail).toHaveLength(MAX_LIVE_POSITIONS)
    expect(trail[0]?.latitude).toBeCloseTo(52.0001)
  })
})

describe('withLivePositions', () => {
  it('adds the positions reported after the last fix of the trip', () => {
    const fetched = trip()
    const trail = [onTheRoad(-1, 52.26), onTheRoad(1, 52.25), onTheRoad(2, 52.24)]

    const driven = withLivePositions(fetched, trail)

    expect(driven.points.map((point) => point.latitude)).toEqual([52.5123, 52.2554, 52.25, 52.24])
    expect(fetched.points).toHaveLength(2)
  })

  it('gives the same trip when nothing is newer than its fixes', () => {
    const fetched = trip()

    expect(withLivePositions(fetched, [onTheRoad(0, 52.2554)])).toBe(fetched)
    expect(withLivePositions(fetched, [])).toBe(fetched)
  })

  it('takes every live position for a trip without fixes', () => {
    const driven = withLivePositions(trip({ points: [] }), [onTheRoad(1, 52.25)])

    expect(driven.points).toHaveLength(1)
  })
})
