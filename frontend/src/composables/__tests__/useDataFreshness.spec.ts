import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { effectScope, reactive } from 'vue'
import { useDataFreshness } from '../useDataFreshness'

const HOUR = 3_600_000
const NOW = new Date('2026-11-28T12:00:00Z')

const store = vi.hoisted(() => ({
  state: null as {
    currentStatus: {
      recordedAt: string
      lastVehicleStateAt: string | null
      lastChargeStateAt: string | null
    } | null
  } | null,
}))

vi.mock('@/stores/vehicle', () => ({ useVehicleStore: () => store.state }))
vi.mock('vue-i18n', () => ({
  useI18n: () => ({
    t: (key: string, params?: Record<string, unknown>) =>
      params ? `${key} ${JSON.stringify(params)}` : key,
  }),
}))
vi.mock('@/utils/format', () => ({ formatDateTime: () => 'DATE' }))
vi.mock('@/composables/useRelativeTime', () => ({
  useRelativeTime: () => ({ relativeTime: () => 'AGO' }),
}))

function hoursAgo(hours: number) {
  return new Date(NOW.getTime() - hours * HOUR).toISOString()
}

function run() {
  const scope = effectScope()
  return scope.run(() => useDataFreshness())!
}

beforeEach(() => {
  vi.useFakeTimers()
  vi.setSystemTime(NOW)
  store.state = reactive({
    currentStatus: {
      recordedAt: hoursAgo(0),
      lastVehicleStateAt: hoursAgo(2),
      lastChargeStateAt: null,
    },
  })
})

afterEach(() => {
  vi.useRealTimers()
})

describe('useDataFreshness', () => {
  it('reads the report time from the gateway stamp, and how fresh it is', () => {
    const { reportedAt, freshness } = run()
    expect(reportedAt.value?.toISOString()).toBe(hoursAgo(2))
    expect(freshness.value).toBe('fresh')

    store.state!.currentStatus!.lastVehicleStateAt = hoursAgo(50)
    expect(freshness.value).toBe('stale')
  })

  it('counts as fresh while there is no status at all', () => {
    store.state!.currentStatus = null
    const { reportedAt, freshness } = run()
    expect(reportedAt.value).toBeNull()
    expect(freshness.value).toBe('fresh')
  })

  // Past a day the relative time is only the date again, so it is left out.
  it('writes a time with how long ago within a day, and the date alone past it', () => {
    const { describeTime } = run()
    expect(describeTime(hoursAgo(3))).toBe(
      'carStatus.withRelative {"time":"DATE","relative":"AGO"}',
    )
    expect(describeTime(hoursAgo(30))).toBe('DATE')
    expect(describeTime(null)).toBeNull()
  })
})
