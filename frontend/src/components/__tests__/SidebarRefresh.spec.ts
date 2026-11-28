import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick } from 'vue'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import SidebarRefresh from '../SidebarRefresh.vue'

const HOUR = 3_600_000
const NOW = new Date('2026-11-28T12:00:00Z')

const store = vi.hoisted(() => ({
  state: null as {
    lastUpdated: Date | null
    currentStatus: {
      recordedAt: string
      lastVehicleStateAt: string | null
      lastChargeStateAt: string | null
    } | null
  } | null,
}))
const refreshing = vi.hoisted(() => ({
  available: true,
  running: false,
  refresh: vi.fn<() => void>(),
}))

vi.mock('@/stores/vehicle', () => ({ useVehicleStore: () => store.state }))
vi.mock('@/composables/useRefresh', async () => {
  const { computed } = await import('vue')
  return {
    useRefresh: () => ({
      canRefresh: computed(() => refreshing.available),
      refreshing: computed(() => refreshing.running),
      disabled: computed(() => false),
      refresh: refreshing.refresh,
    }),
  }
})

const i18n = createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false })

function reportedHoursAgo(hours: number) {
  return new Date(NOW.getTime() - hours * HOUR).toISOString()
}

function mountLine() {
  return mount(SidebarRefresh, { global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } } })
}

beforeEach(async () => {
  vi.useFakeTimers()
  vi.setSystemTime(NOW)
  const { reactive } = await import('vue')
  store.state = reactive({
    lastUpdated: NOW,
    currentStatus: {
      recordedAt: reportedHoursAgo(0),
      lastVehicleStateAt: reportedHoursAgo(1),
      lastChargeStateAt: null,
    },
  })
  refreshing.available = true
  refreshing.running = false
  refreshing.refresh.mockClear()
})

afterEach(() => {
  vi.useRealTimers()
})

describe('SidebarRefresh', () => {
  // One button like log out: the fetched time prominent, when the car reported it below.
  it('is one menu button with the fetched time above the recorded time', async () => {
    const button = mountLine().get('button')

    expect(button.classes()).toEqual(
      expect.arrayContaining(['sidebar-action', 'sidebar-refresh-btn', 'sidebar-refresh--fresh']),
    )
    expect(button.get('.sidebar-refresh__fetched').text()).toContain('common.fetched')
    expect(button.get('.sidebar-refresh__recorded').text()).toContain('common.recorded')
    expect(button.attributes('aria-label')).toBe('control.refreshDetails')

    await button.trigger('click')
    expect(refreshing.refresh).toHaveBeenCalledOnce()
  })

  it.each([
    [23, 'fresh'],
    [25, 'aging'],
    [49, 'stale'],
  ])('colours a report %i hours old as %s', (hours, freshness) => {
    store.state!.currentStatus!.lastVehicleStateAt = reportedHoursAgo(hours)
    const button = mountLine().get('button')

    expect(button.classes()).toContain(`sidebar-refresh--${freshness}`)
    expect(button.attributes('title')).toBe(
      freshness === 'fresh' ? 'control.refresh' : 'common.noReportFor',
    )
  })

  // Old data shows a warning, but a refresh under way turns the arrows rather than the warning.
  it('warns about old data, and turns the arrows while refreshing', () => {
    store.state!.currentStatus!.lastVehicleStateAt = reportedHoursAgo(30)
    expect(mountLine().get('.sidebar-refresh__icon').attributes('icon')).toBe(
      'triangle-exclamation',
    )

    refreshing.running = true
    const icon = mountLine().get('.sidebar-refresh__icon')
    expect(icon.attributes('icon')).toBe('rotate')
    expect(icon.attributes('spin')).toBe('true')
  })

  // A page left open goes stale without any new data arriving.
  it('ages while the page stays open', async () => {
    store.state!.currentStatus!.lastVehicleStateAt = reportedHoursAgo(23.9)
    const wrapper = mountLine()
    expect(wrapper.classes()).toContain('sidebar-refresh--fresh')

    vi.advanceTimersByTime(0.2 * HOUR)
    await nextTick()
    expect(wrapper.classes()).toContain('sidebar-refresh--aging')
  })

  // No command reaches the car without the server: the times stay, as a plain line.
  it('is a plain line without the server, still coloured by age', () => {
    refreshing.available = false
    store.state!.currentStatus!.lastVehicleStateAt = reportedHoursAgo(30)
    const wrapper = mountLine()

    expect(wrapper.find('button').exists()).toBe(false)
    expect(wrapper.classes()).toEqual(
      expect.arrayContaining(['sidebar-timestamp', 'sidebar-refresh--aging']),
    )
    expect(wrapper.text()).toContain('common.fetched')
  })

  it('shows only the recorded time before anything was fetched', () => {
    store.state!.lastUpdated = null
    const wrapper = mountLine()

    expect(wrapper.find('.sidebar-refresh__fetched').exists()).toBe(false)
    expect(wrapper.find('.sidebar-refresh__recorded').exists()).toBe(true)
  })

  it('shows nothing with neither time', () => {
    store.state!.lastUpdated = null
    store.state!.currentStatus = null
    expect(mountLine().html()).toBe('<!--v-if-->')
  })
})
