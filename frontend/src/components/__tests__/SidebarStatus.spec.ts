import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { reactive } from 'vue'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import SidebarStatus from '../SidebarStatus.vue'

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
const refreshing = vi.hoisted(() => ({ available: true, refresh: vi.fn<() => void>() }))
const connection = vi.hoisted(() => ({ value: null as { reachable: boolean } | null }))

vi.mock('@/stores/vehicle', () => ({ useVehicleStore: () => store.state }))
vi.mock('@/composables/useConnection', () => ({ useConnection: () => connection.value }))
vi.mock('@/composables/useRefresh', async () => {
  const { computed } = await import('vue')
  return {
    useRefresh: () => ({
      canRefresh: computed(() => refreshing.available),
      refreshing: computed(() => false),
      disabled: computed(() => false),
      refresh: refreshing.refresh,
    }),
  }
})

const i18n = createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false })

interface RowProps {
  available?: boolean | null
  gatewaySignedOut?: boolean
  liveUpdates?: boolean | null
}

function hoursAgo(hours: number) {
  return new Date(NOW.getTime() - hours * HOUR).toISOString()
}

function mountRow(props: RowProps = {}) {
  return mount(SidebarStatus, {
    props: { available: true, gatewaySignedOut: false, liveUpdates: true, ...props },
    global: {
      plugins: [i18n],
      stubs: { FontAwesomeIcon: true, ConnectionModal: true, DataDetailsModal: true },
    },
  })
}

beforeEach(() => {
  vi.useFakeTimers()
  vi.setSystemTime(NOW)
  store.state = reactive({
    lastUpdated: NOW,
    currentStatus: {
      recordedAt: hoursAgo(0),
      lastVehicleStateAt: hoursAgo(1),
      lastChargeStateAt: null,
    },
  })
  refreshing.available = true
  connection.value = reactive({ reachable: true })
  refreshing.refresh.mockClear()
})

afterEach(() => {
  vi.useRealTimers()
})

describe('SidebarStatus', () => {
  // The connection fills the row; Refresh and the info button sit beside it in one group.
  it('puts the connection beside Refresh and the info button, those two grouped', () => {
    const wrapper = mountRow()
    const buttons = wrapper.findAll('.sidebar-status button')

    expect(buttons).toHaveLength(3)
    expect(buttons.every((b) => b.classes().includes('sidebar-action'))).toBe(true)
    expect(buttons[0]!.classes()).toContain('sidebar-connection-btn--online')
    expect(buttons[0]!.text()).toBe('common.online')
    const group = wrapper.get('.sidebar-status > .sidebar-action-group')
    expect(group.findAll('button').map((b) => b.classes()[2])).toEqual([
      'sidebar-refresh-btn',
      'sidebar-data-btn',
    ])
  })

  it.each<[RowProps, string, string]>([
    [{ available: false }, 'offline', 'common.offline'],
    [{ available: true, gatewaySignedOut: true }, 'signedOut', 'carStatus.signedOut'],
    [{ available: null }, 'unknown', 'carStatus.unknown'],
  ])('names the connection %o as %s', (props, state, text) => {
    const button = mountRow(props).get('.sidebar-connection-btn')

    expect(button.classes()).toContain(`sidebar-connection-btn--${state}`)
    expect(button.text()).toBe(text)
  })

  // The button has room for a few words only: the rest is in its title and in the dialog.
  it('keeps the full text of a failed MG sign-in for the title and the dialog', () => {
    const wrapper = mountRow({ available: true, gatewaySignedOut: true })
    const button = wrapper.get('.sidebar-connection-btn')

    expect(button.attributes('title')).toBe('vehicle.gatewaySignedOut')
    expect(wrapper.findComponent({ name: 'ConnectionModal' }).props('car')).toEqual({
      state: 'signedOut',
      text: 'vehicle.gatewaySignedOut',
    })
  })

  // Without the server nothing new arrives, so the car's last state would pass for the current one.
  it('says there is no connection while the server cannot be reached', () => {
    connection.value!.reachable = false
    const wrapper = mountRow({ available: true })
    const button = wrapper.get('.sidebar-connection-btn')

    expect(button.classes()).toContain('sidebar-connection-btn--noServer')
    expect(button.text()).toBe('carStatus.noServer')
    expect(button.get('font-awesome-icon-stub').attributes('icon')).toBe('link-slash')
    // The dialog still gets the car's last known state.
    expect(wrapper.findComponent({ name: 'ConnectionModal' }).props('car')).toEqual({
      state: 'online',
      text: 'common.online',
    })
  })

  it('opens the connection details from the connection button', async () => {
    const wrapper = mountRow({ available: false, liveUpdates: false })
    const modal = () => wrapper.findComponent({ name: 'ConnectionModal' })
    expect(modal().props('open')).toBe(false)

    await wrapper.get('.sidebar-connection-btn').trigger('click')

    expect(modal().props()).toMatchObject({
      open: true,
      car: { state: 'offline', text: 'common.offline' },
      liveUpdates: false,
    })
  })

  it('refreshes from the Refresh button, and from the data details', async () => {
    const wrapper = mountRow()
    await wrapper.get('.sidebar-refresh-btn').trigger('click')
    wrapper.findComponent({ name: 'DataDetailsModal' }).vm.$emit('refresh')

    expect(refreshing.refresh).toHaveBeenCalledTimes(2)
  })

  // No command reaches the car without the server, so Refresh is not offered meanwhile.
  it('leaves Refresh out without the server', () => {
    refreshing.available = false
    const wrapper = mountRow()

    expect(wrapper.find('.sidebar-refresh-btn').exists()).toBe(false)
    expect(wrapper.find('.sidebar-data-btn').exists()).toBe(true)
  })

  it.each([
    [1, 'fresh', 'circle-info', 'carStatus.dataDetails'],
    [25, 'aging', 'triangle-exclamation', 'carStatus.dataDetailsStale'],
    [49, 'stale', 'triangle-exclamation', 'carStatus.dataDetailsStale'],
  ])('shows a report %i hours old on the info button as %s', (hours, freshness, icon, label) => {
    store.state!.currentStatus!.lastVehicleStateAt = hoursAgo(hours)
    const button = mountRow().get('.sidebar-data-btn')

    expect(button.classes()).toContain(`sidebar-data-btn--${freshness}`)
    expect(button.get('font-awesome-icon-stub').attributes('icon')).toBe(icon)
    expect(button.attributes('aria-label')).toBe(label)
  })

  it('opens the data details from the info button', async () => {
    const wrapper = mountRow()
    await wrapper.get('.sidebar-data-btn').trigger('click')

    expect(wrapper.findComponent({ name: 'DataDetailsModal' }).props('open')).toBe(true)
  })

  it('shows nothing before there is any data', () => {
    store.state!.lastUpdated = null
    store.state!.currentStatus = null

    expect(mountRow().find('.sidebar-status').exists()).toBe(false)
  })
})
