import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createPinia, setActivePinia } from 'pinia'
import en from '@/locales/en.json'
import { formatPeriodRange, presetPeriod, resolvePeriod } from '@/utils/period'
import { WIDE_MEDIA_QUERY } from '@/utils/viewport'
import {
  useChargeHistorySettingsStore,
  chargeSessionPriceKey,
} from '@/stores/chargeHistorySettings'
import { useUiSettingsStore } from '@/stores/settingsUi'
import ChargeHistoryView from '../ChargeHistoryView.vue'
import {
  vehicleApi,
  type ChargeSession,
  type ChargeSessionPowerPoint,
  type Vehicle,
  type VehicleType,
} from '@/services/vehicleApi'
import { InlineTeleport } from '@/__tests__/inlineTeleport'

const replace = vi.fn<(to: unknown) => Promise<void>>()

vi.mock('vue-router', () => ({ useRouter: () => ({ replace }) }))

vi.mock('@/services/vehicleApi', () => ({
  vehicleApi: {
    list: vi.fn<() => Promise<Vehicle[]>>(),
    chargeSessions: vi.fn<() => Promise<ChargeSession[]>>(),
    chargePower: vi.fn<() => Promise<ChargeSessionPowerPoint[]>>(),
  },
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

enableAutoUnmount(afterEach)

function vehicle(vehicleType: VehicleType): Vehicle {
  return {
    id: 1,
    vin: 'FAKEVN00000000001',
    model: 'ZS EV',
    series: null,
    createdAt: '2026-01-01T00:00:00Z',
    vehicleType,
    vehicleTypeOverride: null,
    hvBatteryCapacityKwh: null,
    supportsTargetSoc: true,
    hasPowerTailgate: false,
    seatHeatingMaxLevel: 3,
    hasSteeringWheelHeating: true,
    canHeatBatteryNow: true,
  }
}

function session(startedAt: string, endedAt: string | null): ChargeSession {
  return {
    startedAt,
    endedAt,
    startSocPercent: 40,
    endSocPercent: 80,
    chargingType: 'AC',
    odometerKm: 10000,
    latitude: 52.37,
    longitude: 4.9,
    startBatteryKwh: 28,
    endBatteryKwh: 56,
    batteryEnergyGainedKwh: 28,
    maxPowerKw: 7.2,
  }
}

const ItemStub = {
  name: 'ChargeSessionItem',
  props: ['session', 'energyContext', 'selected'],
  emits: ['select'],
  template:
    '<li class="item-stub" :class="{ selected }" @click="$emit(`select`)">{{ session.startedAt }}</li>',
}

const DetailStub = {
  name: 'ChargeSessionDetail',
  props: [
    'session',
    'previous',
    'energyContext',
    'powerPoints',
    'powerLoading',
    'powerError',
    'manualPrice',
    'defaultRatePerKwh',
    'currency',
  ],
  template:
    '<article class="detail-stub">{{ session.startedAt }}|{{ previous?.startedAt ?? "-" }}</article>',
}

// A window wide enough for the detail beside the list.
function wideWindow() {
  vi.stubGlobal('matchMedia', (query: string) => ({
    matches: query === WIDE_MEDIA_QUERY,
    media: query,
    addEventListener: () => {},
    removeEventListener: () => {},
  }))
}

// The period waits behind the header's filters button, as on the other pages.
async function periodSelect(wrapper: ReturnType<typeof mountView>) {
  await wrapper.get('.toolbar-panel__btn').trigger('click')
  return wrapper.get('[role="dialog"] select')
}

function mountView() {
  return mount(ChargeHistoryView, {
    global: {
      plugins: [i18n],
      stubs: {
        FontAwesomeIcon: true,
        ViewHeader: {
          template:
            '<header><h1>{{ title }}</h1><p class="caption">{{ caption }}</p><slot name="actions" /></header>',
          props: ['title', 'caption'],
        },
        StatusCard: {
          template: '<div class="summary">{{ label }} {{ value }}</div>',
          props: ['label', 'value'],
        },
        ChargeSessionItem: ItemStub,
        ChargeSessionDetail: DetailStub,
        teleport: InlineTeleport,
      },
    },
  })
}

// Monday 19 October 2026, noon.
const NOW = new Date(2026, 9, 19, 12)

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['Date'] })
  vi.setSystemTime(NOW)
  localStorage.clear()
  setActivePinia(createPinia())
  useUiSettingsStore().currency = 'EUR'
  vi.clearAllMocks()
  vi.mocked(vehicleApi.list).mockResolvedValue([vehicle('bev')])
  vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([
    session('2026-10-20T08:00:00Z', null),
    session('2026-10-19T10:00:00Z', '2026-10-19T11:00:00Z'),
  ])
  vi.mocked(vehicleApi.chargePower).mockResolvedValue([])
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('ChargeHistoryView', () => {
  it('asks for the last 90 days', async () => {
    const wrapper = mountView()
    await flushPromises()

    expect(vehicleApi.chargeSessions).toHaveBeenCalledTimes(1)
    const [vin, from, to] = vi.mocked(vehicleApi.chargeSessions).mock.calls[0]!
    expect(vin).toBe('FAKEVN00000000001')
    expect(from).toBe(new Date(2026, 6, 21).toISOString())
    expect(to).toBe(NOW.toISOString())
    expect(wrapper.findAll('.item-stub').map((item) => item.text())).toEqual([
      '2026-10-20T08:00:00Z',
      '2026-10-19T10:00:00Z',
    ])
    expect(wrapper.findAll('.summary')[1]!.text()).toBe('Sessions 2')
    expect(wrapper.get('.caption').text()).toBe(
      formatPeriodRange(resolvePeriod(presetPeriod('last90'), NOW)),
    )
    expect(wrapper.find('.toolbar-panel__count').exists()).toBe(false)
  })

  it('totals the energy of every session and the time of the ended ones', async () => {
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.findAll('.summary').map((card) => card.text())).toEqual([
      `${en.chargeHistory.costOfRefills} ${en.chargeHistory.setRate}`,
      'Sessions 2',
      `${en.chargeHistory.batteryEnergyGained} 56.0`,
      `${en.chargeHistory.timeCharging} 1h 0m`,
    ])
  })

  it('estimates period cost from the default rate and known battery energy', async () => {
    useChargeHistorySettingsStore().defaultRatePerKwh = 0.25
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.find('.summary').text()).toContain('€14.00')
  })

  it('uses a manual session price instead of the default rate', async () => {
    const settings = useChargeHistorySettingsStore()
    settings.defaultRatePerKwh = 0.25
    settings.manualSessionPrices[
      chargeSessionPriceKey('FAKEVN00000000001', '2026-10-20T08:00:00Z')
    ] = 10
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.find('.summary').text()).toContain('€17.00')
  })

  it('saves an edited default rate and updates period cost', async () => {
    const wrapper = mountView()
    await flushPromises()

    const input = wrapper.find('.charge-history-rate input')
    await input.setValue('0.5')
    await input.trigger('change')
    await flushPromises()

    expect(wrapper.find('.summary').text()).toContain('€28.00')
  })

  it('explains each total behind its info button', async () => {
    const wrapper = mountView()
    await flushPromises()

    const buttons = wrapper.findAll('.charge-history-totals .card-info-btn')
    expect(buttons).toHaveLength(4)

    await buttons[2]!.trigger('click')
    const dialog = wrapper.find('[role="dialog"]')
    expect(dialog.find('.detail-modal__title').text()).toBe(en.chargeHistory.batteryEnergyGained)
    expect(dialog.text()).toContain(en.chargeHistory.cardDesc.batteryEnergyGained)
  })

  it('asks again for another period', async () => {
    const wrapper = mountView()
    await flushPromises()

    await (await periodSelect(wrapper)).setValue('lastYear')
    await flushPromises()

    expect(wrapper.get('.caption').text()).toBe(
      formatPeriodRange(resolvePeriod(presetPeriod('lastYear'), NOW)),
    )
    expect(wrapper.get('.toolbar-panel__count').text()).toBe('1')
    const [, from, to] = vi.mocked(vehicleApi.chargeSessions).mock.calls[1]!
    expect(from).toBe(new Date(2025, 0, 1).toISOString())
    expect(to).toBe(new Date(2026, 0, 1).toISOString())
  })

  it('comes back on the period it was left on', async () => {
    const first = mountView()
    await flushPromises()
    await (await periodSelect(first)).setValue('lastYear')
    await flushPromises()
    await vi.waitFor(() =>
      expect(localStorage.getItem('garagestack-settings-ui')).toContain('"preset":"lastYear"'),
    )
    first.unmount()
    setActivePinia(createPinia())
    vi.mocked(vehicleApi.chargeSessions).mockClear()

    const wrapper = mountView()
    await flushPromises()

    expect(((await periodSelect(wrapper)).element as HTMLSelectElement).value).toBe('lastYear')
    const [, from] = vi.mocked(vehicleApi.chargeSessions).mock.calls[0]!
    expect(from).toBe(new Date(2025, 0, 1).toISOString())
  })

  it('sends a plain hybrid to the dashboard without asking for sessions', async () => {
    vi.mocked(vehicleApi.list).mockResolvedValue([vehicle('hev')])
    mountView()
    await flushPromises()

    expect(replace).toHaveBeenCalledWith({ name: 'dashboard' })
    expect(vehicleApi.chargeSessions).not.toHaveBeenCalled()
  })

  it('shows the empty state when no sessions have been recorded', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockResolvedValue([])
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.text()).toContain(en.chargeHistory.empty)
    expect(wrapper.find('.charge-history-list').exists()).toBe(false)
  })

  it('offers a retry when loading fails', async () => {
    vi.mocked(vehicleApi.chargeSessions).mockRejectedValueOnce(new Error('offline'))
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.find('[role="alert"]').exists()).toBe(true)
    await wrapper.find('[role="alert"] button').trigger('click')
    await flushPromises()
    expect(wrapper.findAll('.item-stub')).toHaveLength(2)
  })

  it('shows no detail on a narrow screen until a session is picked, then in a dialog', async () => {
    const wrapper = mountView()
    await flushPromises()

    expect(wrapper.find('.detail-stub').exists()).toBe(false)
    expect(vehicleApi.chargePower).not.toHaveBeenCalled()

    await wrapper.findAll('.item-stub')[1]!.trigger('click')
    await flushPromises()

    expect(wrapper.find('.detail-modal .detail-stub').text()).toBe('2026-10-19T10:00:00Z|-')
    expect(wrapper.findAll('.item-stub')[1]!.classes()).toContain('selected')
    expect(vehicleApi.chargePower).toHaveBeenCalledWith(
      'FAKEVN00000000001',
      '2026-10-19T10:00:00Z',
      '2026-10-19T11:00:00Z',
    )
  })

  it('shows the newest session beside the list on a wide screen, until another is picked', async () => {
    wideWindow()
    const wrapper = mountView()
    await flushPromises()
    const detail = () => wrapper.find('.list-detail__panel .detail-stub')

    // The session before the newest is the next one down the list.
    expect(detail().text()).toBe('2026-10-20T08:00:00Z|2026-10-19T10:00:00Z')
    expect(wrapper.find('.detail-modal .detail-stub').exists()).toBe(false)
    // Still charging: asked up to now.
    expect(vehicleApi.chargePower).toHaveBeenLastCalledWith(
      'FAKEVN00000000001',
      '2026-10-20T08:00:00Z',
      undefined,
    )

    await wrapper.findAll('.item-stub')[1]!.trigger('click')
    await flushPromises()

    expect(detail().text()).toBe('2026-10-19T10:00:00Z|-')
    expect(wrapper.findAll('.item-stub')[1]!.classes()).toContain('selected')
  })

  it('goes back to the newest session for another period', async () => {
    wideWindow()
    const wrapper = mountView()
    await flushPromises()
    await wrapper.findAll('.item-stub')[1]!.trigger('click')

    await (await periodSelect(wrapper)).setValue('lastYear')
    await flushPromises()

    expect(wrapper.find('.list-detail__panel .detail-stub').text()).toContain(
      '2026-10-20T08:00:00Z|',
    )
  })
})
