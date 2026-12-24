import { beforeEach, describe, expect, it } from 'vitest'
import { maintenanceItem } from '@/services/__tests__/maintenanceFixtures'
import { schedule } from '@/services/__tests__/climateScheduleFixtures'
import type { ClimateSchedule } from '@/services/climateScheduleApi'
import type { MaintenanceItem } from '@/services/maintenanceApi'
import { buildAgenda } from '../agenda'
import { browserTimeZone } from '../dates'
import { buildWeek } from '../week'

// A Thursday morning.
const NOW = new Date(2026, 11, 24, 9, 0)
const at = (day: number, hour = 7, minute = 30) => new Date(2026, 11, day, hour, minute)

function week(
  schedules: ClimateSchedule[],
  items: MaintenanceItem[] = [],
  apk: string | null = null,
) {
  return buildWeek(
    buildAgenda({ schedules, items, reminders: [], apkExpiresOn: apk }, NOW),
    schedules,
    NOW,
  )
}

let weekdays: ClimateSchedule

beforeEach(() => {
  weekdays = schedule({ timeZoneId: browserTimeZone(), nextRunUtc: at(25).toISOString() })
})

describe('buildWeek', () => {
  it('is today and the six days after it', () => {
    const days = week([])

    expect(days).toHaveLength(7)
    expect(days[0]!.date).toBe('2026-12-24')
    expect(days[6]!.date).toBe('2026-12-30')
  })

  it('repeats a weekly schedule on each of its days, from its next run on', () => {
    const days = week([weekdays])

    // Friday, then Monday to Wednesday: today's run is over.
    expect(days.map((day) => day.events.map((event) => event.at))).toEqual([
      [],
      [at(25)],
      [],
      [],
      [at(28)],
      [at(29)],
      [at(30)],
    ])
    expect(new Set(days.flatMap((day) => day.events.map((event) => event.key))).size).toBe(4)
  })

  it('shows only the next run where the ones after it are not known', () => {
    const count = (s: ClimateSchedule) => week([s]).flatMap((day) => day.events).length

    expect(count({ ...weekdays, departureLeadMinutes: 15, placeId: 1 })).toBe(1)
    expect(count({ ...weekdays, days: [] })).toBe(1)
    expect(count({ ...weekdays, timeZoneId: 'Pacific/Apia' })).toBe(1)
    expect(count({ ...weekdays, enabled: false, nextRunUtc: null })).toBe(0)
  })

  it('puts what comes due on its day, and leaves out what is further off', () => {
    const oil = maintenanceItem({ id: 1, nextDueDate: '2026-12-26' })
    const later = maintenanceItem({ id: 2, nextDueDate: '2027-01-26' })

    const days = week([], [oil, later], '2026-12-26')

    expect(days[2]!.events.map((event) => event.kind).sort()).toEqual(['apk', 'maintenance'])
    expect(days.flatMap((day) => day.events)).toHaveLength(2)
  })
})
