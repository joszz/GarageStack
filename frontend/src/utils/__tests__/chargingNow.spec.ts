import { describe, expect, it } from 'vitest'
import type { TelemetrySnapshot } from '@/services/vehicleApi'
import { chargeKindNow, clampPercent, isChargingNow, readyAt } from '../chargingNow'

const snapshot = (isCharging: boolean | null) => ({ isCharging }) as TelemetrySnapshot

describe('isChargingNow', () => {
  it('is true for a car that plugs in and is charging', () => {
    expect(isChargingNow(snapshot(true), 'bev')).toBe(true)
    expect(isChargingNow(snapshot(true), 'phev')).toBe(true)
  })

  it('is false when the car is not charging, or does not say', () => {
    expect(isChargingNow(snapshot(false), 'bev')).toBe(false)
    expect(isChargingNow(snapshot(null), 'bev')).toBe(false)
    expect(isChargingNow(null, 'bev')).toBe(false)
  })

  it('is false for a car that never plugs in', () => {
    expect(isChargingNow(snapshot(true), 'hev')).toBe(false)
    expect(isChargingNow(snapshot(true), 'unknown')).toBe(false)
  })
})

describe('chargeKindNow', () => {
  it("takes the gateway's word when it says", () => {
    expect(chargeKindNow('6', null)).toBe('AC')
    expect(chargeKindNow('7', 0)).toBe('DC')
    expect(chargeKindNow('DC', 7.2)).toBe('DC')
  })

  it('reads AC from power through the onboard charger when the car never says', () => {
    expect(chargeKindNow('0', 5.2)).toBe('AC')
    expect(chargeKindNow(null, 6.1)).toBe('AC')
  })

  it('says nothing without power through the onboard charger', () => {
    expect(chargeKindNow('0', 0)).toBeNull()
    expect(chargeKindNow('0', null)).toBeNull()
    expect(chargeKindNow(null, null)).toBeNull()
  })
})

describe('readyAt', () => {
  const recordedAt = '2026-12-17T12:00:00Z'
  const at = (iso: string) => new Date(iso).getTime()

  it('adds the minutes left to the moment of the reading', () => {
    expect(readyAt(recordedAt, 48, at('2026-12-17T12:05:00Z'))?.toISOString()).toBe(
      '2026-12-17T12:48:00.000Z',
    )
  })

  it('gives nothing without a reading or the minutes left', () => {
    expect(readyAt(null, 48, at('2026-12-17T12:05:00Z'))).toBeNull()
    expect(readyAt(recordedAt, null, at('2026-12-17T12:05:00Z'))).toBeNull()
    expect(readyAt(recordedAt, 0, at('2026-12-17T12:05:00Z'))).toBeNull()
  })

  it('gives nothing once that moment has passed, as the reading is too old to say', () => {
    expect(readyAt(recordedAt, 48, at('2026-12-17T13:00:00Z'))).toBeNull()
  })

  it('gives nothing for a time that does not parse', () => {
    expect(readyAt('not a time', 48, at('2026-12-17T12:05:00Z'))).toBeNull()
  })
})

describe('clampPercent', () => {
  it('keeps a percentage between 0 and 100', () => {
    expect(clampPercent(62)).toBe(62)
    expect(clampPercent(-3)).toBe(0)
    expect(clampPercent(104)).toBe(100)
  })

  it('gives nothing for what is not a number', () => {
    expect(clampPercent(null)).toBeNull()
    expect(clampPercent(Number.NaN)).toBeNull()
  })
})
