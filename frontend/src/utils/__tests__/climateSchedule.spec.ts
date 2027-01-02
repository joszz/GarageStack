import { describe, it, expect, afterEach, beforeEach, vi } from 'vitest'
import {
  commandLabel,
  daysSummary,
  departureLabel,
  needsAttention,
  outcomeVariant,
  runLabel,
  runParts,
  settingsSummary,
  usualDeparturesSummary,
  weekdayName,
} from '../climateSchedule'
import { setRegionalFormat } from '@/utils/format'
import { METRIC_UNITS, UnitFormatter } from '@/utils/units'
import { schedule } from '@/services/__tests__/climateScheduleFixtures'

const t = (key: string, named?: Record<string, unknown>) =>
  named ? `${key}(${Object.values(named).join(',')})` : key
const celsius = new UnitFormatter(METRIC_UNITS, (k) => (k === 'units.celsius' ? '°C' : k))

// ICU puts a narrow no-break space before AM and PM.
const plain = (text: string) => text.replace(/\s/g, ' ')

afterEach(() => setRegionalFormat({ region: null, hourCycle: 'h23' }))

describe('daysSummary', () => {
  it('names the common choices', () => {
    expect(daysSummary([], t)).toBe('climateSchedules.days.once')
    expect(daysSummary([1, 2, 3, 4, 5, 6, 7], t)).toBe('climateSchedules.days.everyDay')
    expect(daysSummary([5, 4, 3, 2, 1], t)).toBe('climateSchedules.days.weekdays')
    expect(daysSummary([6, 7], t)).toBe('climateSchedules.days.weekend')
  })

  it('lists any other days in weekday order', () => {
    expect(daysSummary([5, 1, 3], t)).toBe('Mon, Wed, Fri')
  })
})

describe('departures', () => {
  it('names the lead time and the place, or only the lead while the place is not known', () => {
    expect(departureLabel(15, 'Home', t)).toBe('climateSchedules.beforeLeaving(15,Home)')
    expect(departureLabel(15, null, t)).toBe('climateSchedules.beforeLeavingSomewhere(15)')
  })

  it('puts the weekdays that leave at the same time together', () => {
    setRegionalFormat({ region: null, hourCycle: 'h23' })
    const workweek = [1, 2, 3, 4, 5].map((day) => ({
      day: day as 1 | 2 | 3 | 4 | 5,
      time: '07:40',
    }))
    expect(usualDeparturesSummary(workweek, t)).toBe('climateSchedules.days.weekdays 07:40')
    expect(
      usualDeparturesSummary(
        [
          { day: 1, time: '07:40' },
          { day: 3, time: '07:40' },
          { day: 5, time: '08:10' },
        ],
        t,
      ),
    ).toBe('Mon, Wed 07:40 · Fri 08:10')
    expect(usualDeparturesSummary([], t)).toBe('')
  })

  it('counts a run skipped away from the place as nothing to look at', () => {
    expect(outcomeVariant('skippedAway')).toBe('info')
    expect(needsAttention({ lastRunOutcome: 'skippedAway' })).toBe(false)
  })
})

describe('weekdayName', () => {
  it('reads ISO weekdays from Monday', () => {
    expect(weekdayName(1)).toBe('Mon')
    expect(weekdayName(7, 'long')).toBe('Sunday')
  })
})

/**
 * A clock in New Zealand, which goes forward on 27 September 2026 and back on 4 April 2027: the
 * specs run in worker threads, where the time zone cannot be set. Its midnight is near noon in UTC,
 * so days counted from UTC change halfway through the local one.
 */
class AucklandDate extends Date {
  private static readonly SUMMER = [Date.UTC(2026, 8, 26, 14), Date.UTC(2027, 3, 3, 14)] as const

  private static offset(utc: number): number {
    const [from, to] = AucklandDate.SUMMER
    return (utc >= from && utc < to ? 13 : 12) * 3_600_000
  }

  constructor(...args: number[] | [string]) {
    if (typeof args[0] === 'string' || args.length < 2) {
      super(args[0]!)
      return
    }
    const [year, month, day = 1, hour = 0, minute = 0] = args as number[]
    const wall = Date.UTC(year!, month, day, hour, minute)
    super(wall - AucklandDate.offset(wall - 12 * 3_600_000))
  }

  private get wall(): Date {
    return new Date(this.getTime() + AucklandDate.offset(this.getTime()))
  }

  override getFullYear = () => this.wall.getUTCFullYear()
  override getMonth = () => this.wall.getUTCMonth()
  override getDate = () => this.wall.getUTCDate()
}

describe.each([
  ['forward', 2026, 8, 27],
  ['back', 2027, 3, 4],
])('a run around the day the clock goes %s in New Zealand', (_direction, year, month, day) => {
  beforeEach(() => {
    vi.stubGlobal('Date', AucklandDate)
  })
  afterEach(() => {
    vi.unstubAllGlobals()
  })

  it.each([-1, 0, 1])('is today, tomorrow or yesterday by the calendar (day %i)', (offset) => {
    const at = (daysOn: number, hour: number) =>
      new AucklandDate(year, month, day + offset + daysOn, hour, 30)
    for (const now of [at(0, 6), at(0, 22)])
      for (const hour of [0, 7, 23]) {
        expect(runLabel(at(0, hour).toISOString(), now, t)).toContain('when.today')
        expect(runLabel(at(1, hour).toISOString(), now, t)).toContain('when.tomorrow')
        expect(runLabel(at(-1, hour).toISOString(), now, t)).toContain('when.yesterday')
        expect(runParts(at(0, hour).toISOString(), now).day).toBeNull()
      }
  })
})

describe('runLabel', () => {
  const now = new Date(2026, 9, 9, 12, 0)

  it('says today, tomorrow or yesterday for runs close by', () => {
    expect(runLabel(new Date(2026, 9, 9, 18, 0).toISOString(), now, t)).toBe(
      'climateSchedules.when.today(18:00)',
    )
    expect(runLabel(new Date(2026, 9, 10, 7, 30).toISOString(), now, t)).toBe(
      'climateSchedules.when.tomorrow(07:30)',
    )
    expect(runLabel(new Date(2026, 9, 8, 7, 30).toISOString(), now, t)).toBe(
      'climateSchedules.when.yesterday(07:30)',
    )
  })

  it('names the weekday within the week, and the date beyond it', () => {
    expect(runLabel(new Date(2026, 9, 12, 7, 30).toISOString(), now, t)).toBe('Monday 07:30')
    expect(runLabel(new Date(2026, 9, 20, 7, 30).toISOString(), now, t)).toBe('Oct 20 07:30')
  })

  it('writes the date in the order of the region', () => {
    setRegionalFormat({ region: 'NL', hourCycle: 'h23' })
    expect(runLabel(new Date(2026, 9, 20, 7, 30).toISOString(), now, t)).toBe('20 Oct 07:30')
  })
})

describe('runParts', () => {
  const now = new Date(2026, 9, 9, 12, 0)

  it('leaves the day out today, and names it otherwise', () => {
    setRegionalFormat({ region: 'NL', hourCycle: 'h23' })
    expect(runParts(new Date(2026, 9, 9, 18, 0).toISOString(), now)).toEqual({
      time: '18:00',
      day: null,
    })
    expect(runParts(new Date(2026, 9, 10, 7, 30).toISOString(), now)).toEqual({
      time: '7:30',
      day: 'Sat',
    })
    expect(runParts(new Date(2026, 9, 20, 7, 30).toISOString(), now)).toEqual({
      time: '7:30',
      day: '20 Oct',
    })
  })

  it('shows the time on a 12-hour clock when that is the chosen one', () => {
    setRegionalFormat({ region: 'US', hourCycle: 'h12' })
    expect(plain(runParts(new Date(2026, 9, 9, 18, 0).toISOString(), now).time)).toBe('6:00 PM')
  })
})

describe('settingsSummary', () => {
  it('leads with the temperature for normal climate, then the extras', () => {
    expect(settingsSummary(schedule({ rearDefroster: true, seatRightLevel: 1 }), t, celsius)).toBe(
      '21 °C · control.rearDefroster · climateSchedules.seatHeating',
    )
  })

  it('names the mode instead for fan only and front defrost', () => {
    expect(settingsSummary(schedule({ mode: 'front' }), t, celsius)).toBe('control.mode.front')
  })

  it("adds the length once it is past the car's own ten minutes", () => {
    expect(settingsSummary(schedule({ durationMinutes: 30 }), t, celsius)).toBe(
      '21 °C · control.climateRun.minutes(30)',
    )
    expect(settingsSummary(schedule({ durationMinutes: 10 }), t, celsius)).toBe('21 °C')
  })
})

describe('needsAttention and commandLabel', () => {
  it('flags a run that failed, went unanswered or was missed', () => {
    expect(needsAttention(schedule({ lastRunOutcome: 'failed' }))).toBe(true)
    expect(needsAttention(schedule({ lastRunOutcome: 'missed' }))).toBe(true)
    expect(needsAttention(schedule({ lastRunOutcome: 'started' }))).toBe(false)
    expect(needsAttention(schedule({ lastRunOutcome: 'skippedTemperature' }))).toBe(false)
    expect(needsAttention(schedule())).toBe(false)
  })

  it('names a command as the climate popup does', () => {
    expect(commandLabel('seat-left', t)).toBe('vehicle.climateDetail.seatLeft')
    expect(commandLabel('unknown-command', t)).toBe('unknown-command')
  })
})
