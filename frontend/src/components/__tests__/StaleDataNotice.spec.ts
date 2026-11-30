import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reactive } from 'vue'
import { enableAutoUnmount, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import StaleDataNotice from '../StaleDataNotice.vue'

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
const connection = vi.hoisted(() => ({ state: { reachable: true } }))

vi.mock('@/stores/vehicle', () => ({ useVehicleStore: () => store.state }))
vi.mock('@/composables/useConnection', () => ({ useConnection: () => connection.state }))
vi.mock('@/composables/useRefresh', async () => {
  const { computed } = await import('vue')
  return {
    useRefresh: () => ({
      canRefresh: computed(() => true),
      refreshing: computed(() => false),
      disabled: computed(() => false),
      refresh: vi.fn<() => void>(),
    }),
  }
})

enableAutoUnmount(afterEach)

function reportedHoursAgo(hours: number) {
  const at = new Date(NOW.getTime() - hours * HOUR).toISOString()
  store.state = reactive({
    currentStatus: { recordedAt: at, lastVehicleStateAt: at, lastChargeStateAt: null },
  })
}

function mountNotice() {
  const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
  return mount(StaleDataNotice, {
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true, DataDetailsModal: true } },
  })
}

beforeEach(() => {
  vi.useFakeTimers()
  vi.setSystemTime(NOW)
  connection.state = reactive({ reachable: true })
  reportedHoursAgo(1)
})

afterEach(() => {
  vi.useRealTimers()
})

describe('StaleDataNotice', () => {
  it('stays away while the car reported within a day', () => {
    reportedHoursAgo(23)

    expect(mountNotice().find('.page-notice').exists()).toBe(false)
  })

  it.each([25, 72])('says when the car last reported, %i hours on', (hours) => {
    reportedHoursAgo(hours)
    const notice = mountNotice().get('.page-notice')

    expect(notice.attributes('role')).toBe('status')
    expect(notice.text()).toContain(en.carStatus.staleNotice.split(':')[0])
    expect(notice.text()).toContain(en.carStatus.dataDetails)
  })

  it('opens the data details', async () => {
    reportedHoursAgo(30)
    const wrapper = mountNotice()
    const details = () => wrapper.findComponent({ name: 'DataDetailsModal' })

    expect(details().props('open')).toBe(false)
    await wrapper.get('.page-notice__action').trigger('click')
    expect(details().props('open')).toBe(true)
  })

  it('leaves it to the offline notice while the server cannot be reached', () => {
    reportedHoursAgo(30)
    connection.state.reachable = false

    expect(mountNotice().find('.page-notice').exists()).toBe(false)
  })

  it('says nothing before the car has reported at all', () => {
    store.state = reactive({ currentStatus: null })

    expect(mountNotice().find('.page-notice').exists()).toBe(false)
  })
})
