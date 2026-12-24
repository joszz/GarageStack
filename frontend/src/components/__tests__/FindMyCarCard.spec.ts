import { beforeEach, describe, it, expect, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { ref } from 'vue'
import en from '@/locales/en.json'
import FindMyCarCard from '../FindMyCarCard.vue'
import { DetailModalStub } from './stubs'
import type { CommandOutcome, PendingState } from '@/composables/useVehicleCommand'

const state = vi.hoisted(() => ({
  pending: null as PendingState | null,
  lastResult: null as CommandOutcome | null,
}))

vi.mock('@/composables/useVehicleCommand', () => ({
  useVehicleCommand: () => ({
    sending: ref(null),
    lastResult: ref(state.lastResult),
    isPending: () => state.pending !== null,
    pendingState: () => state.pending,
    send: vi.fn<(...args: unknown[]) => Promise<boolean>>().mockResolvedValue(true),
  }),
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

describe('FindMyCarCard', () => {
  beforeEach(() => {
    state.pending = null
    state.lastResult = null
  })

  async function openCard() {
    const wrapper = mount(FindMyCarCard, {
      props: { vin: 'FAKEVN00000000001' },
      global: { plugins: [i18n], stubs: { DetailModal: DetailModalStub, FontAwesomeIcon: true } },
    })
    await wrapper.get('.status-card').trigger('click')
    return wrapper
  }

  it('says it waits for the car on a line of its own, and the button keeps its label', async () => {
    state.pending = 'sent'
    const wrapper = await openCard()

    expect(wrapper.get('[role=status]').text()).toBe(en.control.pending)
    expect(wrapper.get('.btn--pending').text()).toBe(en.control.findMyCarActivate)
  })

  it('says so when the car never answered', async () => {
    state.lastResult = { key: 'find-my-car', ok: true, detail: null, noAnswer: true }

    expect((await openCard()).get('[role=status]').text()).toBe(en.control.noAnswer)
  })

  it('reads Off while the horn is quiet, rather than a dash that looks like missing data', () => {
    const card = mount(FindMyCarCard, {
      props: { vin: 'FAKEVN00000000001' },
      global: { plugins: [i18n], stubs: { DetailModal: true, FontAwesomeIcon: true } },
    }).find('.status-card')

    expect(card.find('.status-card__value').text()).toBe('Off')
    expect(card.classes()).not.toContain('status-card--warning')
  })
})
