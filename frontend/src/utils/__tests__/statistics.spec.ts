import { describe, it, expect } from 'vitest'
import type { DailyStat } from '@/services/vehicleApi'
import { tripSummary } from '@/services/__tests__/tripFixtures'
import {
  averageMovingSpeedKmh,
  averageTripKm,
  batteryDaysBelow,
  batteryVoltageChange,
  bucketHighest,
  bucketLowest,
  highestDay,
  lowestBatteryDay,
  lowestDay,
  bucketAverages,
  bucketDays,
  bucketTickFormat,
  bucketTotals,
  countedDistanceKm,
  hasDailyReadings,
  hasSpeedReadings,
  monthlyTotals,
  parkingSpots,
  peakDriveHour,
  periodCounterTotal,
  periodDistanceKm,
  roundedRange,
  temperatureBands,
  totalDistanceKm,
} from '@/utils/statistics'
import { counterScale } from '@/utils/energy'

const BEV = counterScale('bev', null, 72.5)

describe('trip statistics', () => {
  it('has nothing to say without trips', () => {
    expect(totalDistanceKm([])).toBeNull()
    expect(averageTripKm([])).toBeNull()
    expect(peakDriveHour([])).toBeNull()
    expect(averageMovingSpeedKmh([])).toBeNull()
    expect(parkingSpots([])).toEqual([])
    expect(hasSpeedReadings([])).toBe(false)
  })

  it('adds up and averages the distance', () => {
    const trips = [tripSummary({ distanceKm: 12.5 }), tripSummary({ distanceKm: 7.5 })]

    expect(totalDistanceKm(trips)).toBe(20)
    expect(averageTripKm(trips)).toBe(10)
  })

  it('finds the hour most trips start in, the one seen first winning a tie', () => {
    const at = (hour: number) => new Date(2026, 0, 1, hour, 30).toISOString()
    const trips = [at(17), at(8), at(8), at(17), at(9)].map((startedAt) =>
      tripSummary({ startedAt }),
    )

    expect(peakDriveHour(trips)).toBe(17)
    expect(peakDriveHour([tripSummary({ startedAt: at(7) })])).toBe(7)
  })

  it('counts a spot visited again once and skips trips without an end', () => {
    const spots = parkingSpots([
      tripSummary({ endLatitude: 52.10001, endLongitude: 5.10001 }),
      tripSummary({ endLatitude: 52.10002, endLongitude: 5.10004 }),
      tripSummary({ endLatitude: 52.2, endLongitude: 5.3 }),
      tripSummary({ endLatitude: null, endLongitude: null }),
    ])

    expect(spots).toEqual([
      { lat: 52.10001, lng: 5.10001 },
      { lat: 52.2, lng: 5.3 },
    ])
  })

  it('weighs each trip by the readings behind its average speed', () => {
    const trips = [
      tripSummary({ avgMovingSpeedKmh: 30, movingSpeedSamples: 30 }),
      tripSummary({ avgMovingSpeedKmh: 110, movingSpeedSamples: 10 }),
      tripSummary({ avgMovingSpeedKmh: null, movingSpeedSamples: 0 }),
    ]

    expect(averageMovingSpeedKmh(trips)).toBe(50)
  })

  it('knows whether any trip reported a speed', () => {
    expect(hasSpeedReadings([tripSummary({ maxSpeedKmh: null })])).toBe(false)
    expect(
      hasSpeedReadings([tripSummary({ maxSpeedKmh: null }), tripSummary({ maxSpeedKmh: 0 })]),
    ).toBe(true)
  })
})

export function day(date: string, overrides: Partial<DailyStat> = {}): DailyStat {
  return {
    date,
    evSocPercent: null,
    fuelLevelPercent: null,
    tyrePressureFrontLeft: null,
    tyrePressureFrontRight: null,
    tyrePressureRearLeft: null,
    tyrePressureRearRight: null,
    batteryVoltageLow: null,
    counterTotal: null,
    sinceChargeTotal: null,
    counterUnbacked: false,
    distanceKm: null,
    ...overrides,
  }
}

describe('days, weeks and months', () => {
  it('keeps every day its own point when charting per day', () => {
    const buckets = bucketDays([day('2026-09-25'), day('2026-09-26')], 'day')

    expect(buckets.map((b) => b.key)).toEqual(['2026-09-25', '2026-09-26'])
    expect(buckets[0]!.start).toEqual(new Date(2026, 8, 25))
  })

  // 21 September 2026 is a Monday.
  it('groups days into weeks from Monday', () => {
    const days = ['2026-09-20', '2026-09-21', '2026-09-27', '2026-09-28'].map((d) => day(d))

    const weeks = bucketDays(days, 'week')

    expect(weeks.map((b) => [b.key, b.days.length])).toEqual([
      ['2026-09-14', 1],
      ['2026-09-21', 2],
      ['2026-09-28', 1],
    ])
    // A week cut off by the start of the period is labelled from its first day in it.
    expect(weeks[0]!.start).toEqual(new Date(2026, 8, 20))
    expect(weeks[1]!.start).toEqual(new Date(2026, 8, 21))
  })

  it('groups days into calendar months', () => {
    const days = ['2026-08-31', '2026-09-01', '2026-09-30'].map((d) => day(d))

    expect(bucketDays(days, 'month').map((b) => [b.key, b.days.length])).toEqual([
      ['2026-08-01', 1],
      ['2026-09-01', 2],
    ])
  })

  it('averages levels and adds up energy over a point, leaving an empty point empty', () => {
    const buckets = bucketDays(
      [
        day('2026-09-21', { evSocPercent: 60, counterTotal: 2 }),
        day('2026-09-22', { evSocPercent: 80, counterTotal: 3.5 }),
        day('2026-09-28'),
      ],
      'week',
    )

    expect(bucketAverages(buckets, (d) => d.evSocPercent)).toEqual([70, null])
    expect(bucketTotals(buckets, (d) => d.counterTotal)).toEqual([5.5, null])
  })

  it('names months on the axis by name, and adds the year across a new year', () => {
    const sameYear = bucketDays([day('2026-01-05'), day('2026-03-05')], 'month')
    const twoYears = bucketDays([day('2025-12-05'), day('2026-01-05')], 'month')

    expect(bucketTickFormat(sameYear, 'month')).toEqual({ month: 'short' })
    expect(bucketTickFormat(twoYears, 'month')).toEqual({ month: 'short', year: 'numeric' })
    expect(bucketTickFormat(sameYear, 'day')).toEqual({ day: 'numeric', month: 'short' })
  })

  it('knows whether the car reported anything in the period', () => {
    expect(hasDailyReadings([day('2026-09-25'), day('2026-09-26')])).toBe(false)
    expect(hasDailyReadings([day('2026-09-25', { batteryVoltageLow: 12.5 })])).toBe(true)
  })

  it('tracks the 12 V battery from its first days with a reading to its last', () => {
    const days = [
      day('2026-09-24', { batteryVoltageLow: 12.6 }),
      day('2026-09-25'),
      day('2026-09-26', { batteryVoltageLow: 12.45 }),
    ]

    expect(batteryVoltageChange(days)).toBe(-0.15)
    expect(batteryVoltageChange([day('2026-09-24')])).toBeNull()
  })

  // A cold night takes a tenth off one day's lowest; a week at each end weighs that out.
  it("weighs a week of the 12 V battery's lows at each end, not one cold night", () => {
    // A cold first night, then a battery resting at 12.5 V every day: the first day against the
    // last would read as a rise of half a volt.
    const lows = [12.0, ...Array<number>(13).fill(12.5)]
    const days = lows.map((v, i) =>
      day(`2026-11-${String(i + 1).padStart(2, '0')}`, { batteryVoltageLow: v }),
    )

    expect(batteryVoltageChange(days)).toBe(0.07)
  })

  it("finds the 12 V battery's lowest day and the days it rested below a level", () => {
    const days = [
      day('2026-11-24', { batteryVoltageLow: 12.1 }),
      day('2026-11-25', { batteryVoltageLow: 11.7 }),
      day('2026-11-26'),
      day('2026-11-27', { batteryVoltageLow: 11.9 }),
    ]

    expect(lowestBatteryDay(days)).toEqual({ volts: 11.7, date: '2026-11-25' })
    expect(lowestBatteryDay([day('2026-11-26')])).toBeNull()
    expect(batteryDaysBelow(days, 12.0)).toBe(2)
  })

  it("takes a point's lowest day for a lowest reading", () => {
    const buckets = bucketDays(
      [
        day('2026-11-02', { batteryVoltageLow: 12.3 }),
        day('2026-11-03', { batteryVoltageLow: 11.9 }),
        day('2026-11-10'),
      ],
      'week',
    )

    expect(bucketLowest(buckets, (d) => d.batteryVoltageLow)).toEqual([11.9, null])
  })

  it('widens a chart range to round numbers in the unit shown', () => {
    expect(roundedRange(1.5, 3.5)).toEqual({ min: 1.5, max: 3.5 })
    expect(roundedRange(21.76, 50.76)).toEqual({ min: 20, max: 55 })
  })
})

describe('monthlyTotals', () => {
  it('lists every month of the period with its trips and energy', () => {
    const trips = [
      tripSummary({ startedAt: new Date(2026, 7, 30, 9).toISOString(), distanceKm: 12 }),
      tripSummary({ startedAt: new Date(2026, 8, 2, 9).toISOString(), distanceKm: 30 }),
      tripSummary({ startedAt: new Date(2026, 8, 3, 9).toISOString(), distanceKm: 8 }),
    ]
    const days = [
      day('2026-08-30', { counterTotal: 1.5 }),
      day('2026-09-02', { counterTotal: 4 }),
      day('2026-09-03', { counterTotal: 1 }),
    ]

    const months = monthlyTotals(trips, days, new Date(2026, 6, 20), new Date(2026, 8, 3), BEV)

    expect(months.map((m) => [m.key, m.trips, m.distanceKm, m.counterTotal])).toEqual([
      ['2026-07', 0, 0, null],
      ['2026-08', 1, 12, 1.5],
      ['2026-09', 2, 38, 5],
    ])
  })

  it("pairs each month's counter with the distance the car counted on the same days", () => {
    const days = [
      day('2026-09-01', { counterTotal: 4, distanceKm: 30 }),
      day('2026-09-02', { counterTotal: 0.3, distanceKm: 0 }),
      day('2026-09-03', { counterTotal: 2 }),
    ]

    const months = monthlyTotals([], days, new Date(2026, 7, 20), new Date(2026, 8, 3), BEV)

    expect(months.map((m) => m.used)).toEqual([null, { counter: 4.3, distanceKm: 30 }])
    expect(months.map((m) => m.distanceKm)).toEqual([0, 30])
    expect(months[1]!.counterTotal).toBeCloseTo(6.3, 6)
    expect(months.map((m) => m.counterPartial)).toEqual([false, false])
  })

  it('marks a month with a day of driving whose energy nobody knows', () => {
    const days = [
      // A car that counts, on a day its counter did not come through: its total is its own.
      day('2026-08-20', { counterTotal: 4, distanceKm: 30 }),
      day('2026-08-21', { counterTotal: null, distanceKm: 12 }),
      day('2026-09-02', { counterTotal: null, distanceKm: 48, energyUnknown: true }),
      day('2026-09-03', { counterTotal: 2, distanceKm: 15 }),
    ]

    const months = monthlyTotals([], days, new Date(2026, 7, 20), new Date(2026, 8, 3), BEV)

    expect(months.map((m) => m.counterPartial)).toEqual([false, true])
  })
})

describe('periodDistanceKm', () => {
  const trips = [tripSummary({ distanceKm: 12 }), tripSummary({ distanceKm: 30 })]

  // Trips are drawn between fixes minutes apart, so they come out shorter than the road.
  it("takes the car's own count, a parked day at 0 km included", () => {
    const days = [
      day('2026-11-02', { distanceKm: 13 }),
      day('2026-11-03', { distanceKm: 0 }),
      day('2026-11-04', { distanceKm: 33 }),
      day('2026-11-05'),
    ]
    expect(countedDistanceKm(days)).toBe(46)
    expect(periodDistanceKm(days, trips)).toBe(46)
  })

  it('falls back to the trips for a car that counts no distance', () => {
    expect(countedDistanceKm([day('2026-11-02')])).toBeNull()
    expect(periodDistanceKm([day('2026-11-02')], trips)).toBe(42)
    expect(periodDistanceKm([], [])).toBeNull()
  })
})

describe('periodCounterTotal', () => {
  it('adds up the period, taking the since-last-charge figure for a runaway day', () => {
    const days = [
      day('2026-11-02', { counterTotal: 134.24, sinceChargeTotal: 0.75, counterUnbacked: true }),
      day('2026-11-03', { counterTotal: 1.5 }),
      day('2026-11-04'),
    ]
    expect(periodCounterTotal(days, BEV)).toBeCloseTo(2.25, 6)
    expect(periodCounterTotal([day('2026-11-04')], BEV)).toBeNull()
  })
})

describe('temperatureBands', () => {
  const scale = { unit: 'litres' as const, factor: 1 }

  it('groups the days by their outside temperature, five degrees a band, coldest first', () => {
    const bands = temperatureBands(
      [
        day('2026-04-14', { counterTotal: 250, distanceKm: 50, exteriorTemperature: 12.1 }),
        day('2026-01-14', { counterTotal: 210, distanceKm: 30, exteriorTemperature: -2.5 }),
        day('2026-01-15', { counterTotal: 140, distanceKm: 20, exteriorTemperature: -0.4 }),
        day('2026-01-16', { counterTotal: 0, distanceKm: 0, exteriorTemperature: 0 }),
      ],
      scale,
    )

    expect(bands).toEqual([
      { fromC: -5, used: { counter: 350, distanceKm: 50 }, days: 2 },
      { fromC: 0, used: { counter: 0, distanceKm: 0 }, days: 1 },
      { fromC: 10, used: { counter: 250, distanceKm: 50 }, days: 1 },
    ])
  })

  it('leaves out a day without a temperature or without both counters', () => {
    expect(
      temperatureBands(
        [
          day('2026-04-14', { counterTotal: 250, distanceKm: 50 }),
          day('2026-04-15', { counterTotal: null, distanceKm: 50, exteriorTemperature: 9 }),
          day('2026-04-16', { counterTotal: 250, distanceKm: null, exteriorTemperature: 9 }),
        ],
        scale,
      ),
    ).toEqual([])
  })
})

describe('the lowest and highest of a daily reading', () => {
  const days = [
    day('2026-12-01'),
    day('2026-12-02', { exteriorTemperatureHigh: -3, exteriorTemperatureLow: -8 }),
    day('2026-12-03', { exteriorTemperatureHigh: 6, exteriorTemperatureLow: 0 }),
    day('2026-12-04', { exteriorTemperatureHigh: 6, exteriorTemperatureLow: -8 }),
  ]
  const high = (d: DailyStat) => d.exteriorTemperatureHigh ?? null
  const low = (d: DailyStat) => d.exteriorTemperatureLow ?? null

  it('finds the first day that got there', () => {
    expect(highestDay(days, high)).toEqual({ date: '2026-12-03', value: 6 })
    expect(lowestDay(days, low)).toEqual({ date: '2026-12-02', value: -8 })
    expect(highestDay([day('2026-12-01')], high)).toBeNull()
    expect(lowestDay([], low)).toBeNull()
  })

  it('takes the highest day of each point', () => {
    expect(bucketHighest(bucketDays(days.slice(0, 2), 'day'), high)).toEqual([null, -3])
    expect(bucketHighest(bucketDays(days, 'month'), high)).toEqual([6])
  })
})
