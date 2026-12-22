import { describe, expect, it } from 'vitest'
import type { TelemetrySnapshot } from '@/services/vehicleApi'
import { chargeKindNow, chargingNowState, clampPercent, readyAt } from '../chargingNow'

const snapshot = (
  isCharging: boolean | null,
  chargerConnected: boolean | null = null,
  socTargetPercent: number | null = null,
) => ({ isCharging, chargerConnected, socTargetPercent }) as TelemetrySnapshot

describe('chargingNowState', () => {
  it('is charging for a car that plugs in and is charging', () => {
    expect(chargingNowState(snapshot(true), 62, 'bev')).toBe('charging')
    expect(chargingNowState(snapshot(true), 62, 'phev')).toBe('charging')
    // Charging says the cable is in, whatever the cable reading says.
    expect(chargingNowState(snapshot(true, false), null, 'bev')).toBe('charging')
  })

  it('is complete when the cable is in and the car is at its target', () => {
    expect(chargingNowState(snapshot(false, true, 80), 80, 'bev')).toBe('complete')
    expect(chargingNowState(snapshot(false, true, 80), 85, 'bev')).toBe('complete')
  })

  it('takes a full battery as the target when the car sets none', () => {
    expect(chargingNowState(snapshot(false, true), 100, 'bev')).toBe('complete')
    expect(chargingNowState(snapshot(false, true), 99.6, 'bev')).toBe('complete')
    expect(chargingNowState(snapshot(false, true), 80, 'bev')).toBe('idle')
  })

  it('is idle when the cable is in, nothing charges and the battery is below its target', () => {
    expect(chargingNowState(snapshot(false, true, 80), 62, 'bev')).toBe('idle')
    expect(chargingNowState(snapshot(null, true, 100), 99, 'bev')).toBe('idle')
  })

  it('is idle, not complete, when the car does not say how full it is', () => {
    expect(chargingNowState(snapshot(false, true, 80), null, 'bev')).toBe('idle')
  })

  it('is none when the cable is out, or the car does not say', () => {
    expect(chargingNowState(snapshot(false, false), 100, 'bev')).toBeNull()
    expect(chargingNowState(snapshot(false, null), 100, 'bev')).toBeNull()
    expect(chargingNowState(snapshot(null), 62, 'bev')).toBeNull()
    expect(chargingNowState(null, 62, 'bev')).toBeNull()
  })

  it('is none for a car that never plugs in', () => {
    expect(chargingNowState(snapshot(true, true), 62, 'hev')).toBeNull()
    expect(chargingNowState(snapshot(false, true), 100, 'unknown')).toBeNull()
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
