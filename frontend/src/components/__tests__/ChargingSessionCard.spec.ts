import { describe, it, expect, vi, beforeEach } from 'vitest'
import { ref } from 'vue'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import { createPinia, setActivePinia } from 'pinia'
import en from '@/locales/en.json'
import type { SendOptions } from '@/composables/useVehicleCommand'
import type { TelemetrySnapshot, Vehicle } from '@/services/vehicleApi'
import { useVehicleStore } from '@/stores/vehicle'
import ChargingSessionCard from '../ChargingSessionCard.vue'
import BatteryHeatingCard from '../BatteryHeatingCard.vue'

const send =
  vi.fn<
    (vin: string | null, command: string, value: string, options?: SendOptions) => Promise<boolean>
  >()

vi.mock('@/composables/useVehicleCommand', () => ({
  useVehicleCommand: () => ({
    sending: ref(null),
    lastResult: ref(null),
    isPending: () => false,
    pendingState: () => null,
    send,
  }),
}))

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
const global = {
  plugins: [i18n],
  stubs: { DetailModal: { template: '<div><slot /></div>' }, FontAwesomeIcon: true },
}
const VIN = 'FAKEVN00000000001'

function mountCard(props: Record<string, unknown> = {}) {
  return mount(ChargingSessionCard, {
    props: {
      vin: VIN,
      isCharging: null,
      chargerConnected: null,
      chargingType: null,
      chargingCableLock: null,
      obcPowerSinglePhase: null,
      obcPowerThreePhase: null,
      hvPower: null,
      remainingChargingTime: null,
      bmsChargeStatus: null,
      lastChargeEndPercent: null,
      chargingLastStartAt: null,
      chargingLastEndAt: null,
      chargingScheduleMode: null,
      chargingScheduleStartTime: null,
      chargingScheduleEndTime: null,
      canChargeUntilTarget: false,
      ...props,
    },
    global,
  })
}

function button(wrapper: ReturnType<typeof mount>, label: string) {
  const found = wrapper.findAll('button').find((b) => b.text() === label)
  if (!found) throw new Error(`No button "${label}" in: ${wrapper.text()}`)
  return found
}

// What the last send would take as done, asked of a snapshot holding only `fields`.
function confirmedBy(fields: Partial<TelemetrySnapshot>): boolean | undefined {
  return send.mock.lastCall?.[3]?.isConfirmed?.(fields as TelemetrySnapshot)
}

beforeEach(() => {
  setActivePinia(createPinia())
  send.mockReset()
  send.mockResolvedValue(true)
})

describe('ChargingSessionCard', () => {
  // Issue #570: a single-phase charger showed its three-phase figure, in watts labelled kW.
  it('sums up the phase figure that matches what the battery takes', () => {
    const text = mountCard({
      obcPowerSinglePhase: 4.34,
      obcPowerThreePhase: 2.51,
      hvPower: -4.0,
      remainingChargingTime: 15,
    }).text()

    expect(text).toContain('4.3 kW · 15 min')
  })

  it("words the car's charging state instead of the gateway's code", () => {
    const text = mountCard({ bmsChargeStatus: 'CONNECTED_NOT_CHARGING' }).text()

    expect(text).toContain('Connected, not charging')
    expect(text).not.toContain('CONNECTED_NOT_CHARGING')
  })

  // Discussion #527: a Marvel R showed the gateway's raw "6" as its charging type.
  it("words the gateway's charging type as AC or DC", () => {
    const wrapper = mountCard({ chargingType: '6' })

    expect(wrapper.find('.badge-info').text()).toBe('AC')
    expect(mountCard({ chargingType: '7' }).text()).toContain('DC')
  })

  it("leaves out a charging type that is the car's state, not AC or DC", () => {
    const wrapper = mountCard({ chargingType: '10', isCharging: false })

    expect(wrapper.text()).not.toContain('Charging type')
    expect(wrapper.text()).not.toContain('10')
  })

  it("words the charging schedule's mode", () => {
    const text = mountCard({
      bmsChargeStatus: 'UNPLUGGED',
      chargingScheduleMode: 'UNTIL_CONFIGURED_TIME',
      chargingScheduleStartTime: '23:00',
    }).text()

    expect(text).toContain('Until the set time')
  })

  it('shows when the last charge started next to when it ended', () => {
    const text = mountCard({
      bmsChargeStatus: 'CHARGE_DONE',
      chargingLastStartAt: '2026-10-10T22:00:00Z',
      chargingLastEndAt: '2026-10-11T04:30:00Z',
    }).text()

    expect(text).toContain('Last charge started')
    expect(text).toContain('Last charge ended')
  })

  it('shows the level the last charge ended at as a whole percentage', () => {
    const text = mountCard({ bmsChargeStatus: 'CHARGE_DONE', lastChargeEndPercent: 99.86 }).text()

    expect(text).toContain('100%')
    expect(text).toContain('Charge level at the end')
  })

  it('starts charging a car that is plugged in, until it reports charging', async () => {
    const wrapper = mountCard({ isCharging: false, chargerConnected: true })

    await button(wrapper, 'Start').trigger('click')

    expect(send.mock.lastCall?.slice(0, 3)).toEqual([VIN, 'charging', 'true'])
    expect(confirmedBy({ isCharging: false })).toBe(false)
    expect(confirmedBy({ isCharging: true })).toBe(true)
  })

  // A charge stopped by a stray tap can leave the car short in the morning.
  it('stops a charge that is running only at a second tap', async () => {
    const wrapper = mountCard({ isCharging: true, chargerConnected: true })

    await button(wrapper, 'Stop').trigger('click')
    expect(send).not.toHaveBeenCalled()

    await button(wrapper, 'Tap again to stop').trigger('click')
    expect(send.mock.lastCall?.slice(0, 3)).toEqual([VIN, 'charging', 'false'])
  })

  it('asks for the cable before a charge can start', () => {
    const wrapper = mountCard({ isCharging: false, chargerConnected: false })

    expect(button(wrapper, 'Start').attributes('disabled')).toBeDefined()
    expect(wrapper.text()).toContain('Plug the car in to start charging.')
  })

  it('locks the cable at one tap', async () => {
    const wrapper = mountCard({ chargingCableLock: false })

    await button(wrapper, 'Lock').trigger('click')

    expect(send.mock.lastCall?.slice(0, 3)).toEqual([VIN, 'charging-cable-lock', 'true'])
    expect(confirmedBy({ chargingCableLock: true })).toBe(true)
  })

  // Anyone holding an unlocked phone could free the cable to take it.
  it('unlocks the cable only at a second tap', async () => {
    const wrapper = mountCard({ chargingCableLock: true })

    await button(wrapper, 'Unlock').trigger('click')
    expect(send).not.toHaveBeenCalled()

    await button(wrapper, 'Tap again to unlock').trigger('click')
    expect(send.mock.lastCall?.slice(0, 3)).toEqual([VIN, 'charging-cable-lock', 'false'])
  })

  it('offers no charging button before the car reports whether it charges', () => {
    const wrapper = mountCard({ bmsChargeStatus: 'UNPLUGGED' })

    expect(wrapper.findAll('button').map((b) => b.text())).not.toContain('Start')
  })
})

describe('BatteryHeatingCard', () => {
  function mountHeating(props: Record<string, unknown> = {}) {
    return mount(BatteryHeatingCard, {
      props: {
        vin: VIN,
        batteryHeating: false,
        scheduleMode: null,
        scheduleStartTime: null,
        ...props,
      },
      global,
    })
  }

  it("words the schedule's on and off", () => {
    const text = mountHeating({ scheduleMode: 'off', scheduleStartTime: '06:00' }).text()

    expect(text).toContain('Off')
    expect(text).not.toContain('off')
  })

  it('switches the heating on, until the car reports it on', async () => {
    await button(mountHeating(), 'Heat').trigger('click')

    expect(send.mock.lastCall?.slice(0, 3)).toEqual([VIN, 'battery-heating', 'true'])
    expect(confirmedBy({ batteryHeating: true })).toBe(true)
  })

  it('switches running heating off', async () => {
    await button(mountHeating({ batteryHeating: true }), 'Stop').trigger('click')

    expect(send.mock.lastCall?.slice(0, 3)).toEqual([VIN, 'battery-heating', 'false'])
  })

  // Issue #849: MG refuses the command on a car that heats its battery only on a schedule (BHI 0).
  it('offers only the schedule on a car that heats its battery on a schedule only', () => {
    useVehicleStore().vehicles = [{ vin: VIN, canHeatBatteryNow: false } as Vehicle]
    const wrapper = mountHeating({ scheduleMode: 'on', scheduleStartTime: '06:30' })

    expect(wrapper.findAll('button').some((b) => b.text() === 'Heat')).toBe(false)
    expect(wrapper.text()).toContain(en.vehicle.batteryHeating.scheduleOnly)
    expect(wrapper.findComponent({ name: 'BatteryHeatingScheduleForm' }).exists()).toBe(true)
  })

  it('offers the switch on a car that can heat now, without the schedule-only note', () => {
    useVehicleStore().vehicles = [{ vin: VIN, canHeatBatteryNow: true } as Vehicle]
    const wrapper = mountHeating()

    expect(button(wrapper, 'Heat').exists()).toBe(true)
    expect(wrapper.text()).not.toContain(en.vehicle.batteryHeating.scheduleOnly)
  })
})
