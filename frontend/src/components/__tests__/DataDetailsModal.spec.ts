import { beforeEach, describe, expect, it, vi } from 'vitest'
import { reactive, ref } from 'vue'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import DataDetailsModal from '../DataDetailsModal.vue'
import { DetailModalStub } from './stubs'
import type { DataFreshness } from '@/utils/dataFreshness'

const store = vi.hoisted(() => ({
  state: null as {
    lastUpdated: Date | null
    currentStatus: { lastVehicleStateAt: string | null; lastChargeStateAt: string | null } | null
  } | null,
}))
const fresh = vi.hoisted(() => ({
  freshness: null as { value: DataFreshness } | null,
  reportedAt: null as { value: Date | null } | null,
}))

vi.mock('@/stores/vehicle', () => ({ useVehicleStore: () => store.state }))
vi.mock('@/composables/useDataFreshness', () => ({
  useDataFreshness: () => ({
    freshness: fresh.freshness,
    reportedAt: fresh.reportedAt,
    describeTime: (at: Date | string | null | undefined) =>
      at ? (typeof at === 'string' ? at : at.toISOString()) : null,
  }),
}))

const i18n = createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false })

function mountModal(canRefresh = true) {
  return mount(DataDetailsModal, {
    props: { open: true, canRefresh, refreshing: false, refreshDisabled: false },
    global: { plugins: [i18n], stubs: { DetailModal: DetailModalStub, FontAwesomeIcon: true } },
  })
}

function labels(wrapper: ReturnType<typeof mountModal>) {
  return wrapper.findAll('.detail-list__item-label').map((l) => l.text())
}

beforeEach(() => {
  store.state = reactive({
    lastUpdated: new Date('2026-11-28T12:00:00Z'),
    currentStatus: { lastVehicleStateAt: '2026-11-28T10:00:00Z', lastChargeStateAt: null },
  })
  fresh.freshness = ref<DataFreshness>('fresh')
  fresh.reportedAt = ref<Date | null>(new Date('2026-11-28T10:00:00Z'))
})

describe('DataDetailsModal', () => {
  it('shows when the app fetched the data and when the car reported it', () => {
    const wrapper = mountModal()

    expect(labels(wrapper)).toEqual(['carStatus.fetched', 'carStatus.reported'])
    expect(wrapper.text()).toContain('2026-11-28T12:00:00.000Z')
    expect(wrapper.text()).toContain('carStatus.pollingHint')
    expect(wrapper.find('.detail-list__item--alert').exists()).toBe(false)
  })

  // The two can be far apart, for a car that never sends charge data or a failed charge poll.
  it('adds the vehicle and charging stamps when the car sent both', () => {
    store.state!.currentStatus!.lastChargeStateAt = '2026-11-26T08:00:00Z'

    expect(labels(mountModal())).toEqual([
      'carStatus.fetched',
      'carStatus.reported',
      'carStatus.vehicleState',
      'carStatus.chargeState',
    ])
  })

  it.each(['aging', 'stale'] as const)('warns about %s data and says why', (freshness) => {
    fresh.freshness!.value = freshness
    const wrapper = mountModal()

    expect(wrapper.get('.detail-list__item--alert').text()).toContain('carStatus.reported')
    const warning = wrapper.get(`.detail-modal__hint--${freshness}`)
    expect(warning.text()).toBe('carStatus.staleWarning')
    expect(warning.attributes('role')).toBe('status')
  })

  it('offers Refresh while the server can be reached', async () => {
    const wrapper = mountModal()
    await wrapper.get('.btn-primary').trigger('click')
    expect(wrapper.emitted('refresh')).toHaveLength(1)

    expect(mountModal(false).find('.btn-primary').exists()).toBe(false)
  })
})
