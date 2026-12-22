import { afterEach, describe, it, expect } from 'vitest'
import { asksWhoDrove, driverName, driversOnBoard, matchesDriver, phoneLabel } from '../drivers'
import { logEntry } from '@/services/__tests__/tripLogFixtures'
import type { VehicleDriver } from '@/services/driversApi'

const drivers: VehicleDriver[] = [
  { id: 1, name: 'Sam', trackerIds: ['fake-tracker'] },
  { id: 2, name: 'Robin', trackerIds: [] },
]

const t = (key: string, named?: Record<string, unknown>) =>
  named ? `${key} ${JSON.stringify(named)}` : key

describe('drivers', () => {
  afterEach(() => localStorage.clear())

  it('asks who drove only when two drivers were on board and nobody is known', () => {
    expect(asksWhoDrove(logEntry({ onBoardDriverIds: [1, 2], driverId: null }))).toBe(true)
    expect(asksWhoDrove(logEntry({ onBoardDriverIds: [1, 2], driverId: 2 }))).toBe(false)
    expect(asksWhoDrove(logEntry({ onBoardDriverIds: [1], driverId: null }))).toBe(false)
    expect(asksWhoDrove(logEntry({}))).toBe(false)
  })

  it('lists the drivers on board in the order the car lists them', () => {
    const entry = logEntry({ onBoardDriverIds: [2, 1] })
    expect(driversOnBoard(entry, drivers).map((d) => d.name)).toEqual(['Sam', 'Robin'])
  })

  it('names a driver, and nobody for an id the car has not', () => {
    expect(driverName(drivers, 2)).toBe('Robin')
    expect(driverName(drivers, 9)).toBeNull()
    expect(driverName(drivers, null)).toBeNull()
  })

  it('filters by one driver, by nobody known, or not at all', () => {
    const sams = logEntry({ driverId: 1 })
    const nobodys = logEntry({ driverId: null })
    expect(matchesDriver(sams, 1)).toBe(true)
    expect(matchesDriver(nobodys, 1)).toBe(false)
    expect(matchesDriver(nobodys, 'unknown')).toBe(true)
    expect(matchesDriver(sams, 'unknown')).toBe(false)
    expect(matchesDriver(sams, null)).toBe(true)
  })

  it('tells this device from another phone with the app and a Dawarich tracker', () => {
    localStorage.setItem('garagestack-phone-tracker', 'fakedevice1')
    expect(phoneLabel('app:fakedevice1', t)).toBe('drivers.phone.thisDevice')
    expect(phoneLabel('app:0123456789abcdef', t)).toBe('drivers.phone.app {"id":"01234567"}')
    expect(phoneLabel('fake-tracker', t)).toBe('drivers.phone.dawarich {"id":"fake-tracker"}')
  })
})
