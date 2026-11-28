import { describe, expect, it } from 'vitest'
import { AGING_AFTER_HOURS, STALE_AFTER_HOURS, dataFreshness, lastReportAt } from '../dataFreshness'

const HOUR = 3_600_000
const NOW = new Date('2026-11-28T12:00:00Z').getTime()

describe('lastReportAt', () => {
  // As the API's NewestReportAt: the newest of the gateway's two stamps.
  it('takes the newer of the vehicle and charge state stamps', () => {
    const at = lastReportAt({
      recordedAt: '2026-11-28T11:59:00Z',
      lastVehicleStateAt: '2026-11-27T08:00:00Z',
      lastChargeStateAt: '2026-11-27T09:30:00Z',
    })
    expect(at.toISOString()).toBe('2026-11-27T09:30:00.000Z')
  })

  // A replayed message writes a new row, but keeps the gateway's old stamp.
  it('passes over the row time while a gateway stamp is there', () => {
    const at = lastReportAt({
      recordedAt: '2026-11-28T11:59:00Z',
      lastVehicleStateAt: '2026-11-25T08:00:00Z',
      lastChargeStateAt: null,
    })
    expect(at.toISOString()).toBe('2026-11-25T08:00:00.000Z')
  })

  it('falls back on the row time without any stamp', () => {
    const at = lastReportAt({
      recordedAt: '2026-11-28T11:59:00Z',
      lastVehicleStateAt: null,
      lastChargeStateAt: null,
    })
    expect(at.toISOString()).toBe('2026-11-28T11:59:00.000Z')
  })
})

describe('dataFreshness', () => {
  const hoursAgo = (hours: number) => new Date(NOW - hours * HOUR)

  it('is fresh within a day, the gateway polling a sleeping car once a day', () => {
    expect(dataFreshness(hoursAgo(0), NOW)).toBe('fresh')
    expect(dataFreshness(hoursAgo(AGING_AFTER_HOURS - 0.01), NOW)).toBe('fresh')
  })

  it('ages past a missed daily poll', () => {
    expect(dataFreshness(hoursAgo(AGING_AFTER_HOURS), NOW)).toBe('aging')
    expect(dataFreshness(hoursAgo(STALE_AFTER_HOURS - 0.01), NOW)).toBe('aging')
  })

  it('is stale from when the stale-data alert goes out by default', () => {
    expect(dataFreshness(hoursAgo(STALE_AFTER_HOURS), NOW)).toBe('stale')
    expect(dataFreshness(hoursAgo(24 * 30), NOW)).toBe('stale')
  })
})
