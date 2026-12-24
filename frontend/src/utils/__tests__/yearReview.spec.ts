import { describe, expect, it } from 'vitest'
import type { DailyStat } from '@/services/vehicleApi'
import type { TripLogEntry } from '@/services/tripLogApi'
import { logEntry } from '@/services/__tests__/tripLogFixtures'
import {
  drivenInTheSouth,
  DAY_LEVELS,
  REVIEW_DESTINATIONS,
  heatmapDays,
  reviewYear,
  seasonEfficiencies,
  seasonOf,
  yearBounds,
} from '@/utils/yearReview'

// Local times without a zone, so the day, month and year read the same wherever the test runs.
function trip(id: number, start: string, minutes: number, km: number, to = 'Utrecht') {
  const startedAt = new Date(start)
  return logEntry({
    id,
    startedAt: startedAt.toISOString(),
    endedAt: new Date(startedAt.getTime() + minutes * 60_000).toISOString(),
    distanceKm: km,
    odometerStartKm: null,
    odometerEndKm: null,
    notes: to,
  })
}

// The test names a destination through the notes, so it needs no places or geocoder.
const byNotes = (entry: TripLogEntry) => entry.notes

function day(date: string, counterTotal: number, distanceKm: number): DailyStat {
  return {
    date,
    evSocPercent: null,
    fuelLevelPercent: null,
    tyrePressureFrontLeft: null,
    tyrePressureFrontRight: null,
    tyrePressureRearLeft: null,
    tyrePressureRearRight: null,
    batteryVoltageLow: null,
    counterTotal,
    sinceChargeTotal: null,
    counterUnbacked: false,
    distanceKm,
  }
}

describe('yearBounds', () => {
  it('runs from the first of January to the next first of January on this clock', () => {
    const { from, to } = yearBounds(2026)
    expect(from).toEqual(new Date(2026, 0, 1))
    expect(to).toEqual(new Date(2027, 0, 1))
  })
})

describe('reviewYear', () => {
  const entries = [
    trip(1, '2026-03-02T08:00:00', 30, 20),
    trip(2, '2026-03-03T08:00:00', 45, 120, 'Amsterdam'),
    trip(3, '2026-03-04T08:00:00', 15, 10),
    trip(4, '2026-07-10T17:00:00', 60, 60),
    // Another year and a hidden trip count for nothing.
    trip(5, '2025-12-31T23:00:00', 30, 500),
    { ...trip(6, '2026-07-11T10:00:00', 30, 900), isHidden: true },
  ]

  it('adds up the trips of the year only, without hidden ones', () => {
    const review = reviewYear(entries, 2026, byNotes)
    expect(review.trips).toBe(4)
    expect(review.distanceKm).toBe(210)
    expect(review.drivingMinutes).toBe(150)
    expect(review.daysDriven).toBe(4)
  })

  it("counts a trip's distance on the odometer, as the trip log does, where it has one", () => {
    const review = reviewYear(
      [
        trip(1, '2026-03-02T08:00:00', 30, 115),
        // GPS cuts the corners: 112.3 km of fixes on 120 km of road.
        {
          ...trip(2, '2026-03-03T08:00:00', 90, 112.3),
          odometerStartKm: 12000,
          odometerEndKm: 12120,
        },
      ],
      2026,
      byNotes,
    )
    expect(review.distanceKm).toBe(235)
    expect(review.months[2]!.distanceKm).toBe(235)
    expect(review.dayKm[61]).toBe(120)
    expect(review.longestTrip?.id).toBe(2)
    expect(review.longestTripKm).toBe(120)
  })

  it('finds the longest trip, run of days, busiest month and favourite weekday', () => {
    const review = reviewYear(entries, 2026, byNotes)
    expect(review.longestTrip?.id).toBe(2)
    expect(review.longestStreakDays).toBe(3)
    expect(review.busiestMonth).toBe(2)
    expect(review.months[2]).toEqual({ month: 2, distanceKm: 150, trips: 3 })
    // 2, 3 and 4 March 2026 are a Monday, Tuesday and Wednesday; 10 July a Friday: a tie goes to
    // the first weekday counted.
    expect(review.favouriteWeekday).toBe(1)
  })

  it('names the most visited destinations first, and only so many', () => {
    const many = Array.from({ length: REVIEW_DESTINATIONS + 2 }, (_, i) =>
      trip(i + 10, `2026-05-${String(i + 1).padStart(2, '0')}T08:00:00`, 10, 5, `Town ${i}`),
    )
    const review = reviewYear([...entries, ...many], 2026, byNotes)
    expect(review.destinations).toHaveLength(REVIEW_DESTINATIONS)
    expect(review.destinations[0]).toEqual({ label: 'Utrecht', visits: 3 })
    expect(review.destinations[1]).toEqual({ label: 'Amsterdam', visits: 1 })
  })

  it('leaves an end without a name out of the destinations', () => {
    const review = reviewYear(entries, 2026, () => null)
    expect(review.destinations).toEqual([])
  })

  it('has nothing to point at in a year without trips', () => {
    const review = reviewYear(entries, 2024, byNotes)
    expect(review.trips).toBe(0)
    expect(review.longestTrip).toBeNull()
    expect(review.busiestMonth).toBeNull()
    expect(review.favouriteWeekday).toBeNull()
    expect(review.longestStreakDays).toBe(0)
  })
})

describe('reviewYear dayKm', () => {
  it('has every day of the year, with the distance driven on it', () => {
    const review = reviewYear([trip(1, '2024-12-31T08:00:00', 10, 42)], 2024, byNotes)
    // 2024 was a leap year.
    expect(review.dayKm).toHaveLength(366)
    expect(review.dayKm[365]).toBe(42)
    expect(review.dayKm.slice(0, 365).every((km) => km === 0)).toBe(true)
  })
})

describe('heatmapDays', () => {
  it('starts the first week on its Monday and steps the days by distance', () => {
    const dayKm = Array.from({ length: 365 }, () => 0)
    dayKm[0] = 100
    dayKm[1] = 10
    dayKm[2] = 60
    // 1 January 2026 was a Thursday: three places before it in its week.
    const { lead, days } = heatmapDays(2026, dayKm)
    expect(lead).toBe(3)
    expect(days).toHaveLength(365)
    expect(days.slice(0, 4).map((d) => d.level)).toEqual([DAY_LEVELS, 1, 3, 0])
    expect(days[364]!.date).toEqual(new Date(2026, 11, 31))
  })
})

describe('seasonOf', () => {
  it('puts December with the winter that follows it', () => {
    expect([11, 0, 1].map(seasonOf)).toEqual(['winter', 'winter', 'winter'])
    expect([2, 5, 8].map(seasonOf)).toEqual(['spring', 'summer', 'autumn'])
  })
})

describe('seasons south of the equator', () => {
  it('are half a year apart from the north', () => {
    const days = [day('2026-01-10', 20, 100), day('2026-12-20', 10, 50), day('2026-07-01', 15, 100)]
    expect(seasonEfficiencies(days, { unit: 'kwh', factor: 1 }, 'kwh', true)).toEqual([
      { season: 'winter', efficiency: { quantity: 'energyPerDistance', metric: 150 } },
      { season: 'summer', efficiency: { quantity: 'energyPerDistance', metric: 200 } },
    ])
  })

  it('go by where most trips ended', () => {
    const north = { endLatitude: 52.4, isHidden: false }
    const south = { endLatitude: -23.5, isHidden: false }
    const hidden = { ...south, isHidden: true }
    expect(drivenInTheSouth([south, south, north])).toBe(true)
    expect(drivenInTheSouth([south, north])).toBe(false)
    expect(drivenInTheSouth([])).toBe(false)
    expect(drivenInTheSouth([north, hidden, hidden])).toBe(false)
  })
})

describe('seasonEfficiencies', () => {
  it('gives each season with enough driving what it used per distance', () => {
    const days = [
      day('2026-01-10', 20, 100),
      day('2026-12-20', 10, 50),
      day('2026-07-01', 15, 100),
      // Too little driving in spring to say anything.
      day('2026-04-01', 1, 2),
    ]
    const seasons = seasonEfficiencies(days, { unit: 'kwh', factor: 1 }, 'kwh')
    expect(seasons).toEqual([
      { season: 'winter', efficiency: { quantity: 'energyPerDistance', metric: 200 } },
      { season: 'summer', efficiency: { quantity: 'energyPerDistance', metric: 150 } },
    ])
  })
})
