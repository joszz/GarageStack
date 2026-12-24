import { describe, expect, it } from 'vitest'
import { buildAgenda, entryTitle, relativeDay, type AgendaSources } from '../agenda'
import { maintenanceItem } from '@/services/__tests__/maintenanceFixtures'
import { schedule } from '@/services/__tests__/climateScheduleFixtures'
import { reminder } from '@/services/__tests__/reminderFixtures'

// A Wednesday morning.
const NOW = new Date(2026, 11, 2, 9, 0)

const t = (key: string) => key

function agenda(sources: Partial<AgendaSources>) {
  return buildAgenda(
    { schedules: [], items: [], reminders: [], apkExpiresOn: null, ...sources },
    NOW,
  )
}

describe('buildAgenda', () => {
  it('lists the overdue first, then everything by date, then what is due by distance alone', () => {
    const entries = agenda({
      schedules: [schedule({ id: 1, nextRunUtc: '2026-12-03T06:30:00Z' })],
      items: [
        maintenanceItem({
          id: 1,
          name: 'Service',
          dueStatus: 'ok',
          nextDueDate: '2027-01-14T00:00:00Z',
        }),
        maintenanceItem({
          id: 2,
          name: 'Oil',
          dueStatus: 'overdue',
          nextDueDate: '2026-11-20T00:00:00Z',
        }),
        maintenanceItem({ id: 3, name: 'Tyres', dueStatus: 'dueSoon', nextDueOdometerKm: 45000 }),
      ],
      apkExpiresOn: '2026-12-20',
    })

    expect(entries.map((e) => e.key)).toEqual([
      'maintenance-2',
      'climate-1',
      'apk',
      'maintenance-1',
      'maintenance-3',
    ])
    expect(entries[0]!.overdue).toBe(true)
  })

  it("takes a schedule's next run only, and leaves one switched off out", () => {
    const entries = agenda({
      schedules: [
        schedule({ id: 1, nextRunUtc: '2026-12-03T06:30:00Z' }),
        schedule({ id: 2, enabled: false, nextRunUtc: '2026-12-03T07:30:00Z' }),
        schedule({ id: 3, nextRunUtc: null }),
      ],
    })

    expect(entries.map((e) => e.key)).toEqual(['climate-1'])
  })

  it('has the reminders, one gone by first', () => {
    const entries = agenda({
      reminders: [
        reminder({ id: 1, dueOn: '2026-12-02' }),
        reminder({ id: 2, dueOn: '2026-12-01' }),
      ],
    })

    expect(entries.map((e) => [e.key, e.overdue])).toEqual([
      ['reminder-2', true],
      ['reminder-1', false],
    ])
    expect(entryTitle(entries[0]!, String)).toBe('Renew the insurance')
  })

  it('leaves out a maintenance item with nothing due to show', () => {
    const entries = agenda({
      items: [
        maintenanceItem({ id: 1, dueStatus: 'ok' }),
        maintenanceItem({ id: 2, dueStatus: 'unknown' }),
      ],
    })

    expect(entries).toEqual([])
  })

  it("puts a due date on its own calendar day, wherever the browser's clock is", () => {
    const [entry] = agenda({
      items: [maintenanceItem({ nextDueDate: '2027-06-01T00:00:00Z' })],
    })

    expect(entry!.at).toEqual(new Date(2027, 5, 1))
  })

  it('marks an APK that ran out as overdue', () => {
    expect(agenda({ apkExpiresOn: '2026-12-01' })[0]!.overdue).toBe(true)
    expect(agenda({ apkExpiresOn: '2026-12-02' })[0]!.overdue).toBe(false)
  })
})

describe('a maintenance item due by distance', () => {
  const tyres = maintenanceItem({ nextDueOdometerKm: 45000, expectedDueDate: '2027-02-10' })

  it('stands on the day it is expected to come due', () => {
    const [entry] = agenda({ items: [tyres] })

    expect(entry).toMatchObject({ expected: true, at: new Date(2027, 1, 10) })
  })

  it('goes by its own date when that comes first, or has passed', () => {
    const sooner = { ...tyres, nextDueDate: '2027-01-05T00:00:00Z' }
    expect(agenda({ items: [sooner] })[0]).toMatchObject({
      expected: false,
      at: new Date(2027, 0, 5),
    })

    const overdue = { ...tyres, dueStatus: 'overdue' as const, nextDueDate: '2027-06-01' }
    expect(agenda({ items: [overdue] })[0]).toMatchObject({ expected: false, overdue: true })
  })

  it('is left out while it is fine and no day can be told', () => {
    expect(agenda({ items: [{ ...tyres, expectedDueDate: null }] })).toEqual([])
  })
})

describe('relativeDay', () => {
  it('says today and tomorrow, and otherwise how far off the day is', () => {
    expect(relativeDay(new Date(2026, 11, 2, 18, 0), NOW, t)).toBe('planner.today')
    expect(relativeDay(new Date(2026, 11, 3), NOW, t)).toBe('planner.tomorrow')
    expect(relativeDay(new Date(2026, 11, 8), NOW, t)).toBe('In 6 days')
    expect(relativeDay(new Date(2026, 10, 20), NOW, t)).toBe('12 days ago')
  })
})
