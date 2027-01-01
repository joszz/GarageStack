import { describe, it, expect, vi, beforeEach } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import { ref } from 'vue'
import en from '@/locales/en'
import ClimateDetailCard from '../ClimateDetailCard.vue'
import { DetailModalStub } from './stubs'
import type { ClimateRun } from '@/services/climateRunApi'
import type { Vehicle } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import type { CommandOutcome, PendingState } from '@/composables/useVehicleCommand'

const commandState = vi.hoisted(() => ({
  pending: {} as Record<string, PendingState>,
  lastResult: null as CommandOutcome | null,
}))

const send = vi.fn<(...args: unknown[]) => Promise<boolean>>().mockResolvedValue(true)
const push = vi.fn<(to: unknown) => void>()

vi.mock('vue-router', () => ({ useRouter: () => ({ push }) }))

vi.mock('@/services/climateScheduleApi', () => ({
  climateScheduleApi: {
    list: vi.fn<() => Promise<unknown[]>>().mockResolvedValue([
      { id: 1, enabled: true, startTime: '07:30', nextRunUtc: null },
      { id: 2, enabled: false, startTime: '08:00', nextRunUtc: null },
    ]),
  },
}))

const runApi = vi.hoisted(() => ({
  get: vi.fn<(vin: string) => Promise<ClimateRun | null>>(),
  start: vi.fn<(vin: string, mode: string, minutes: number) => Promise<ClimateRun>>(),
  extend: vi.fn<(vin: string) => Promise<ClimateRun>>(),
  stop: vi.fn<(vin: string) => Promise<void>>(),
}))

vi.mock('@/services/climateRunApi', () => ({ climateRunApi: runApi }))

const carSettings = vi.hoisted(() => ({ defaultMinutes: 10 }))

vi.mock('@/services/vehicleApi', async (importOriginal) => {
  const original = await importOriginal<typeof import('@/services/vehicleApi')>()
  const none = {
    hvBatteryCapacityKwh: null,
    tyreLowBar: null,
    tyreGoodBar: null,
    tyreHighBar: null,
    tyreDropBar: null,
    auxBatteryLowVolt: null,
    lowFuelPercent: null,
    lowEvPercent: null,
    climateRunMinutes: null,
    vehicleType: null,
  }
  return {
    ...original,
    vehicleApi: {
      ...original.vehicleApi,
      settings: () =>
        Promise.resolve({
          values: none,
          defaults: { ...none, climateRunMinutes: carSettings.defaultMinutes },
        }),
    },
  }
})

function run(overrides: Partial<ClimateRun> = {}): ClimateRun {
  const now = Date.now()
  return {
    mode: 'on',
    startedAt: new Date(now - 5 * 60_000).toISOString(),
    until: new Date(now + 15 * 60_000).toISOString(),
    active: true,
    restarts: 0,
    nextRestartAt: new Date(now + 5 * 60_000).toISOString(),
    endedAt: null,
    endReason: null,
    endDetail: null,
    ...overrides,
  }
}

vi.mock('@/composables/useVehicleCommand', () => ({
  useVehicleCommand: () => ({
    sending: ref(null),
    lastResult: ref(commandState.lastResult),
    isPending: (key: string) => key in commandState.pending,
    pendingState: (key: string) => commandState.pending[key] ?? null,
    send,
    waitUntilSettled: vi.fn<() => Promise<void>>().mockResolvedValue(undefined),
  }),
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function mountCard(props: Record<string, unknown> = {}) {
  return mount(ClimateDetailCard, {
    props: {
      vin: 'FAKEVN00000000001',
      climateOn: true,
      climateMode: 'on',
      remoteTemperature: 21,
      interiorTemperature: 19,
      exteriorTemperature: 4,
      heatedSeatFrontLeft: 0,
      heatedSeatFrontRight: 0,
      rearWindowDefroster: false,
      steeringWheelHeating: false,
      ...props,
    },
    global: {
      plugins: [i18n],
      stubs: { DetailModal: DetailModalStub, FontAwesomeIcon: true },
    },
  })
}

async function open(wrapper: ReturnType<typeof mountCard>) {
  await wrapper.find('.status-card').trigger('click')
}

function button(wrapper: ReturnType<typeof mountCard>, label: string) {
  return wrapper.findAll('button').find((b) => b.text() === label)!
}

describe('ClimateDetailCard', () => {
  it('says there is no reading when the car did not measure the outside temperature', async () => {
    const outside = async (props: Record<string, unknown>) => {
      const wrapper = mountCard({ exteriorTemperature: null, ...props })
      await open(wrapper)
      return wrapper
        .findAll('.detail-list__item')
        .map((row) => row.text())
        .find((text) => text.includes('Exterior temp'))
    }

    expect(await outside({ exteriorUnmeasured: true })).toContain('No reading')
    expect(await outside({})).toBeUndefined()
    expect(await outside({ exteriorTemperature: 0 })).toContain('0 °C')
  })

  beforeEach(() => {
    setActivePinia(createPinia())
    send.mockClear()
    push.mockClear()
    runApi.get.mockReset().mockResolvedValue(null)
    runApi.start.mockReset().mockResolvedValue(run())
    runApi.extend.mockReset().mockResolvedValue(run())
    carSettings.defaultMinutes = 10
    commandState.pending = {}
    commandState.lastResult = null
  })

  describe('while a command is on its way', () => {
    async function openModal() {
      const wrapper = mountCard()
      await open(wrapper)
      return wrapper
    }

    it('says so on a line of its own, and Apply keeps its label', async () => {
      commandState.pending = { climate: 'sent' }
      const wrapper = await openModal()

      expect(wrapper.get('.detail-modal__footer-status').text()).toBe(en.control.pending)
      expect(wrapper.get('.btn--pending').text()).toBe(en.common.apply)
    })

    it('goes by the one still unanswered when the car carried out another', async () => {
      commandState.pending = { 'climate-temperature': 'accepted', climate: 'sent' }
      expect((await openModal()).get('.detail-modal__footer-status').text()).toBe(
        en.control.pending,
      )

      commandState.pending = { climate: 'accepted' }
      expect((await openModal()).get('.detail-modal__footer-status').text()).toBe(
        en.control.accepted,
      )
    })

    it('says why the car refused, whichever command it was', async () => {
      commandState.lastResult = { key: 'seat-left', ok: false, detail: 'vehicle asleep' }

      expect((await openModal()).get('[role=alert]').text()).toContain('vehicle asleep')
    })
  })

  it("offers how long to keep climate on when switching it on, starting on the car's default", async () => {
    carSettings.defaultMinutes = 20
    const wrapper = mountCard({ climateOn: false, climateMode: 'off' })
    await open(wrapper)
    await flushPromises()

    await wrapper.find('input[role="switch"]').trigger('change')

    expect(button(wrapper, '20 min').attributes('aria-pressed')).toBe('true')
    expect(button(wrapper, '40 min').exists()).toBe(true)
  })

  it('starts a run of the chosen length once the car took the climate command', async () => {
    const wrapper = mountCard({ climateOn: false, climateMode: 'off' })
    await open(wrapper)
    await flushPromises()

    await wrapper.find('input[role="switch"]').trigger('change')
    await button(wrapper, '30 min').trigger('click')
    await button(wrapper, 'Apply').trigger('click')
    await flushPromises()

    expect(send.mock.calls[0]!.slice(1, 3)).toEqual(['climate', 'on'])
    expect(runApi.start).toHaveBeenCalledWith('FAKEVN00000000001', 'on', 30)
  })

  it('starts no run when climate is switched off', async () => {
    const wrapper = mountCard()
    await open(wrapper)

    await wrapper.find('input[role="switch"]').trigger('change')
    expect(button(wrapper, '20 min')).toBeUndefined()
    await button(wrapper, 'Apply').trigger('click')
    await flushPromises()

    expect(runApi.start).not.toHaveBeenCalled()
  })

  it('says until when a run keeps climate on, and extends it by ten minutes', async () => {
    runApi.get.mockResolvedValue(run())
    const wrapper = mountCard()
    await flushPromises()

    expect(wrapper.find('.status-card__value').text()).toContain('until')

    await open(wrapper)
    expect(wrapper.text()).toContain('Keeps climate on until')
    await button(wrapper, '+10 min').trigger('click')
    await flushPromises()

    expect(runApi.extend).toHaveBeenCalledWith('FAKEVN00000000001')
  })

  it('offers no extension once the run is at its longest', async () => {
    runApi.get.mockResolvedValue(run({ until: new Date(Date.now() + 39.5 * 60_000).toISOString() }))
    const wrapper = mountCard()
    await flushPromises()
    await open(wrapper)

    expect(wrapper.text()).toContain('Keeps climate on until')
    expect(button(wrapper, '+10 min')).toBeUndefined()
  })

  it('says so when the car would not start climate again', async () => {
    runApi.get.mockResolvedValue(
      run({
        active: false,
        endedAt: new Date(Date.now() - 60_000).toISOString(),
        endReason: 'restartFailed',
        endDetail: 'limit reached',
      }),
    )
    const wrapper = mountCard({ climateOn: false, climateMode: 'off' })
    await flushPromises()
    await open(wrapper)

    expect(wrapper.text()).toContain(
      'Climate stopped early: the car would not start it again. limit reached',
    )
    expect(wrapper.text()).not.toContain('Keeps climate on until')
  })

  it('names a running climate mode other than normal climate on the card', () => {
    const wrapper = mountCard({ climateMode: 'blowingonly' })

    expect(wrapper.find('.status-card__value').text()).toContain('Fan only')
  })

  it('starts the mode chips on the running mode', async () => {
    const wrapper = mountCard({ climateMode: 'front' })
    await open(wrapper)

    expect(button(wrapper, 'Front defrost').attributes('aria-pressed')).toBe('true')
  })

  it('sends the chosen mode, and no temperature, when switching to fan only', async () => {
    const wrapper = mountCard()
    await open(wrapper)

    await button(wrapper, 'Fan only').trigger('click')
    expect(wrapper.find('input[type="range"]').attributes('disabled')).toBeDefined()

    await button(wrapper, 'Apply').trigger('click')
    await flushPromises()

    expect(send).toHaveBeenCalledTimes(1)
    expect(send.mock.calls[0]!.slice(0, 3)).toEqual(['FAKEVN00000000001', 'climate', 'blowingonly'])
  })

  it('hides the mode chips and sends off when climate is switched off', async () => {
    const wrapper = mountCard({ climateMode: 'front' })
    await open(wrapper)

    await wrapper.find('input[role="switch"]').trigger('change')
    expect(wrapper.find('.toggle-chip-group').exists()).toBe(false)

    await button(wrapper, 'Apply').trigger('click')
    await flushPromises()

    expect(send.mock.calls[0]!.slice(0, 3)).toEqual(['FAKEVN00000000001', 'climate', 'off'])
  })

  it('confirms a mode change only once the car reports that mode', async () => {
    const wrapper = mountCard()
    await open(wrapper)

    await button(wrapper, 'Front defrost').trigger('click')
    await button(wrapper, 'Apply').trigger('click')
    await flushPromises()

    const { isConfirmed } = send.mock.calls[0]![3] as {
      isConfirmed: (s: { climateOn: boolean | null; climateMode: string | null }) => boolean
    }
    expect(isConfirmed({ climateOn: true, climateMode: 'on' })).toBe(false)
    expect(isConfirmed({ climateOn: true, climateMode: 'front' })).toBe(true)
  })

  it('switches the steering wheel heating on, until the car reports it on', async () => {
    const wrapper = mountCard()
    await open(wrapper)

    await wrapper.find('input[aria-label="Steering wheel heating"]').trigger('change')
    await button(wrapper, 'Apply').trigger('click')
    await flushPromises()

    expect(send.mock.calls).toHaveLength(1)
    expect(send.mock.calls[0]!.slice(0, 3)).toEqual([
      'FAKEVN00000000001',
      'steering-wheel-heating',
      'true',
    ])
    const { isConfirmed } = send.mock.calls[0]![3] as {
      isConfirmed: (s: { steeringWheelHeating: boolean | null }) => boolean
    }
    expect(isConfirmed({ steeringWheelHeating: false })).toBe(false)
    expect(isConfirmed({ steeringWheelHeating: true })).toBe(true)
  })

  it('says which commands of one Apply have more to follow', async () => {
    const wrapper = mountCard()
    await open(wrapper)

    await button(wrapper, 'Front defrost').trigger('click')
    await wrapper.find('input[aria-label="Steering wheel heating"]').trigger('change')
    await button(wrapper, 'Apply').trigger('click')
    await flushPromises()

    const options = send.mock.calls.map((call) => call[3] as { moreToCome: boolean })
    expect(options.map(({ moreToCome }) => moreToCome)).toEqual([true, false])
  })

  it('offers no steering wheel heating before the car reports it', async () => {
    const wrapper = mountCard({ steeringWheelHeating: null })
    await open(wrapper)

    expect(wrapper.find('input[aria-label="Steering wheel heating"]').exists()).toBe(false)
  })

  // Switched off in the settings: hidden at once, while the status still holds the reading.
  it('offers no steering wheel heating once the car is said to have none', async () => {
    useVehicleStore().vehicles = [
      { vin: 'FAKEVN00000000001', hasSteeringWheelHeating: false } as Vehicle,
    ]
    const wrapper = mountCard()
    await open(wrapper)

    expect(wrapper.find('input[aria-label="Steering wheel heating"]').exists()).toBe(false)
  })

  describe('seat heating', () => {
    const driverSeat = 'input[aria-label="Driver seat heat"]'

    function carWithSeats(seatHeatingMaxLevel: number) {
      useVehicleStore().vehicles = [{ vin: 'FAKEVN00000000001', seatHeatingMaxLevel } as Vehicle]
    }

    it('offers three levels before the car is known', async () => {
      const wrapper = mountCard()
      await open(wrapper)

      expect(wrapper.find(driverSeat).attributes('max')).toBe('3')
    })

    it('offers off and on for seats that only switch on and off', async () => {
      carWithSeats(1)
      const wrapper = mountCard()
      await open(wrapper)

      const seat = wrapper.find(driverSeat)
      expect(seat.attributes('max')).toBe('1')
      await seat.setValue('1')
      expect(seat.attributes('aria-valuetext')).toBe('On')
      await button(wrapper, 'Apply').trigger('click')
      await flushPromises()

      expect(send.mock.calls.map((c) => c.slice(1, 3))).toEqual([['seat-left', '1']])
    })

    it('reads an on/off seat reported at a higher level as on, without a change to send', async () => {
      carWithSeats(1)
      const wrapper = mountCard({ heatedSeatFrontLeft: 2 })
      await open(wrapper)

      expect(wrapper.find(driverSeat).attributes('aria-valuetext')).toBe('On')
      expect(button(wrapper, 'Apply').attributes('disabled')).toBeDefined()
    })

    it('shows the level the car reports, without a control, where MG offers no remote seat heating', async () => {
      carWithSeats(0)
      const wrapper = mountCard({ heatedSeatFrontLeft: 2 })
      await open(wrapper)

      expect(wrapper.find(driverSeat).exists()).toBe(false)
      expect(wrapper.text()).toContain('Medium')
      expect(wrapper.text()).toContain(en.vehicle.climateDetail.seatNotRemote)
    })
  })

  it('links to the schedules, with how many are switched on', async () => {
    const wrapper = mountCard()
    await open(wrapper)
    await flushPromises()

    const link = wrapper.find('.detail-list__item--link')
    expect(link.text()).toContain('Climate schedules')
    expect(link.text()).toContain('1 active')

    await link.trigger('click')
    expect(push).toHaveBeenCalledWith({ name: 'climateSchedules' })
  })
})
