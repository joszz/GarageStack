import { beforeEach, describe, expect, it, vi } from 'vitest'
import { nextTick, reactive, ref } from 'vue'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import ConnectionModal from '../ConnectionModal.vue'
import { DetailModalStub } from './stubs'
import type { CarConnection } from '@/utils/carConnection'
import { TROUBLESHOOTING_URL } from '@/utils/projectLinks'

const store = vi.hoisted(() => ({
  state: null as { currentStatus: { lastVehicleStateAt: string | null } | null } | null,
}))
const connection = vi.hoisted(() => ({ value: null as { reachable: boolean } | null }))
const gateway = vi.hoisted(() => ({ signedIn: null as { value: boolean | null } | null }))
const phoneGps = vi.hoisted(() => ({
  paused: null as { value: boolean } | null,
  refresh: vi.fn<() => Promise<void>>(),
}))

vi.mock('@/stores/vehicle', () => ({ useVehicleStore: () => store.state }))
vi.mock('@/composables/useConnection', () => ({ useConnection: () => connection.value }))
vi.mock('@/composables/useGatewayStatus', () => ({
  useGatewayStatus: () => ({ signedIn: gateway.signedIn }),
}))
vi.mock('@/composables/usePhoneGpsStatus', () => ({
  usePhoneGpsStatus: () => ({
    paused: phoneGps.paused,
    message: { value: 'why and since when' },
    refresh: phoneGps.refresh,
  }),
}))
vi.mock('@/composables/useDataFreshness', () => ({
  useDataFreshness: () => ({ describeTime: (at: string | null | undefined) => at ?? null }),
}))

const i18n = createI18n({ legacy: false, locale: 'en', missingWarn: false, fallbackWarn: false })

const ONLINE: CarConnection = { state: 'online', text: 'common.online' }

function mountModal(car: CarConnection = ONLINE, liveUpdates: boolean | null = true) {
  return mount(ConnectionModal, {
    props: { open: true, car, liveUpdates },
    global: {
      plugins: [i18n],
      stubs: { DetailModal: DetailModalStub, FontAwesomeIcon: true },
    },
  })
}

function row(wrapper: ReturnType<typeof mountModal>, label: string) {
  return wrapper.findAll('.detail-list__item').find((r) => r.text().includes(label))
}

beforeEach(() => {
  store.state = reactive({ currentStatus: { lastVehicleStateAt: '2026-11-28T10:00:00Z' } })
  connection.value = reactive({ reachable: true })
  gateway.signedIn = ref<boolean | null>(true)
  phoneGps.paused = ref(false)
  phoneGps.refresh.mockReset()
})

describe('ConnectionModal', () => {
  it('shows the car, when it was last online, and every link to it', () => {
    const wrapper = mountModal()

    expect(row(wrapper, 'carStatus.status')?.get('.badge-success').text()).toBe('common.online')
    expect(row(wrapper, 'carStatus.lastOnline')?.text()).toContain('2026-11-28T10:00:00Z')
    expect(row(wrapper, 'carStatus.gateway')?.get('.badge-success').text()).toBe(
      'carStatus.signedIn',
    )
    expect(row(wrapper, 'carStatus.server')?.get('.badge-success').text()).toBe(
      'carStatus.reachable',
    )
    expect(row(wrapper, 'carStatus.liveUpdates')?.get('.badge-success').text()).toBe(
      'carStatus.connected',
    )
    // Only the links' own hint, with where to look when one fails: an online car needs no explaining.
    expect(wrapper.findAll('.detail-modal__hint').map((p) => p.text())).toEqual([
      'carStatus.linksHint common.troubleshooting',
    ])
    const guide = wrapper.get('.detail-modal__hint a')
    expect(guide.attributes('href')).toBe(TROUBLESHOOTING_URL)
    expect(guide.attributes('target')).toBe('_blank')
  })

  it('explains an offline car and a failed MG sign-in', () => {
    expect(mountModal({ state: 'offline', text: 'common.offline' }).text()).toContain(
      'carStatus.offlineHint',
    )

    gateway.signedIn!.value = false
    const signedOut = mountModal({ state: 'signedOut', text: 'vehicle.gatewaySignedOut' })
    expect(signedOut.text()).toContain('vehicle.gatewaySignedOutHint')
    expect(row(signedOut, 'carStatus.gateway')?.find('.badge-danger').exists()).toBe(true)
  })

  it('marks what is down: the server, paused live updates', () => {
    connection.value!.reachable = false
    const wrapper = mountModal(ONLINE, false)

    expect(row(wrapper, 'carStatus.server')?.get('.badge-danger').text()).toBe(
      'carStatus.unreachable',
    )
    // The car and its MG account are only what this page last heard: grey, with the reason.
    expect(row(wrapper, 'carStatus.status')?.get('.badge-secondary').text()).toBe('common.online')
    expect(row(wrapper, 'carStatus.gateway')?.get('.badge-secondary').text()).toBe(
      'carStatus.signedIn',
    )
    expect(wrapper.text()).toContain('carStatus.noServerHint')
    expect(row(wrapper, 'carStatus.liveUpdates')?.get('.badge-warning').text()).toBe(
      'carStatus.paused',
    )
  })

  it('leaves out live updates before they were started, and an unknown last online', () => {
    store.state!.currentStatus = null
    gateway.signedIn!.value = null
    const wrapper = mountModal(ONLINE, null)

    expect(row(wrapper, 'carStatus.liveUpdates')).toBeUndefined()
    expect(row(wrapper, 'carStatus.lastOnline')).toBeUndefined()
    expect(row(wrapper, 'carStatus.gateway')?.text()).toContain('carStatus.notKnown')
  })

  it('asks about phone GPS as it opens, and shows it only while it stands still', async () => {
    const wrapper = mountModal()
    expect(phoneGps.refresh).toHaveBeenCalledOnce()
    expect(row(wrapper, 'dawarich.title')).toBeUndefined()

    phoneGps.paused!.value = true
    await nextTick()

    expect(row(wrapper, 'dawarich.title')?.get('.badge-warning').text()).toBe('carStatus.paused')
    expect(wrapper.text()).toContain('why and since when')
  })
})
