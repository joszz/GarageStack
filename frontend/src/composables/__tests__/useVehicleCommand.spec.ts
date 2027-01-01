import { describe, it, expect, beforeEach, vi, afterEach } from 'vitest'
import { mount } from '@vue/test-utils'
import { defineComponent, nextTick } from 'vue'
import { setActivePinia, createPinia } from 'pinia'
import { vehicleApi } from '@/services/vehicleApi'
import type { TelemetrySnapshot } from '@/services/vehicleApi'
import { useVehicleCommand } from '@/composables/useVehicleCommand'
import { useVehicleStore } from '@/stores/vehicle'
import { removeVibrate, stubVibrate } from '@/utils/__tests__/vibrateStub'

vi.mock('@/services/vehicleApi', () => ({
  vehicleApi: {
    sendCommand: vi.fn<(vin: string, command: string, value: string) => Promise<void>>(),
  },
}))

// Typed reference to the mock after hoisting is resolved
const sendCommandMock = vi.mocked(vehicleApi.sendCommand)

function makeSnapshot(overrides: Partial<TelemetrySnapshot> = {}): TelemetrySnapshot {
  return {
    id: 1,
    vehicleId: 1,
    recordedAt: new Date().toISOString(),
    fuelLevelPercent: null,
    fuelRangeKm: null,
    odometerKm: null,
    isLocked: null,
    engineRunning: null,
    climateOn: null,
    climateMode: null,
    driverDoorOpen: null,
    passengerDoorOpen: null,
    rearLeftDoorOpen: null,
    rearRightDoorOpen: null,
    trunkOpen: null,
    bonnetOpen: null,
    driverWindowOpen: null,
    passengerWindowOpen: null,
    rearLeftWindowOpen: null,
    rearRightWindowOpen: null,
    latitude: null,
    longitude: null,
    speed: null,
    heading: null,
    batteryVoltage: null,
    interiorTemperature: null,
    exteriorTemperature: null,
    evSocPercent: null,
    electricRangeKm: null,
    isCharging: null,
    sunRoofOpen: null,
    tyrePressureFrontLeft: null,
    tyrePressureFrontRight: null,
    tyrePressureRearLeft: null,
    tyrePressureRearRight: null,
    mileageOfTheDay: null,
    powerUsageOfDay: null,
    mileageSinceLastCharge: null,
    hvVoltage: null,
    hvCurrent: null,
    hvPower: null,
    hvSocKwh: null,
    hvTotalCapacityKwh: null,
    powerUsageSinceLastCharge: null,
    chargerConnected: null,
    hvBatteryActive: null,
    lightsMainBeam: null,
    lightsDippedBeam: null,
    lightsSide: null,
    remoteTemperature: null,
    heatedSeatFrontLeft: null,
    heatedSeatFrontRight: null,
    rearWindowDefroster: null,
    steeringWheelHeating: null,
    isAvailable: null,
    lastVehicleStateAt: null,
    lastChargeStateAt: null,
    currentJourneyDistance: null,
    chargingType: null,
    chargingCableLock: null,
    remainingChargingTime: null,
    obcCurrent: null,
    obcVoltage: null,
    obcPowerSinglePhase: null,
    obcPowerThreePhase: null,
    batteryHeating: null,
    batteryHeatingScheduleMode: null,
    batteryHeatingScheduleStartTime: null,
    elevation: null,
    bmsChargeStatus: null,
    lastChargeEndingPower: null,
    chargingLastStartAt: null,
    chargingLastEndAt: null,
    chargingStopReason: null,
    socTargetPercent: null,
    chargeCurrentLimit: null,
    chargingScheduleMode: null,
    chargingScheduleStartTime: null,
    chargingScheduleEndTime: null,
    onboardChargerPlugStatus: null,
    offboardChargerPlugStatus: null,
    ...overrides,
  }
}

describe('useVehicleCommand', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    sendCommandMock.mockReset()
    vi.useFakeTimers()
  })

  afterEach(() => {
    vi.useRealTimers()
  })

  it.each([null, undefined])('sends nothing without a car (%s)', async (vin) => {
    const { send, sending, lastResult } = useVehicleCommand()

    expect(await send(vin, 'lock', 'True')).toBe(false)

    expect(sending.value).toBeNull()
    expect(lastResult.value).toBeNull()
    expect(sendCommandMock).not.toHaveBeenCalled()
  })

  it('leaves a command the API took pending, with a good result', async () => {
    sendCommandMock.mockResolvedValue(undefined)
    const { send, sending, lastResult, isPending } = useVehicleCommand()

    expect(await send('VIN1', 'climate', 'on')).toBe(true)

    expect(sending.value).toBeNull()
    expect(lastResult.value).toEqual({ key: 'climate', ok: true, detail: null })
    expect(isPending('climate')).toBe(true)
  })

  it('leaves nothing pending after a request that failed, and says so', async () => {
    sendCommandMock.mockRejectedValue(new Error('API error'))
    const { send, sending, lastResult, isPending } = useVehicleCommand()

    expect(await send('VIN1', 'climate', 'on')).toBe(false)

    expect(sending.value).toBeNull()
    expect(lastResult.value).toEqual({ key: 'climate', ok: false, detail: null })
    expect(isPending('climate')).toBe(false)
  })

  it('sets sending to the command name while the request is in flight', async () => {
    const { send, sending } = useVehicleCommand()
    let sendingDuringCall: string | null = null
    sendCommandMock.mockImplementation(async () => {
      sendingDuringCall = sending.value
    })
    await send('VIN1', 'climate', 'on')
    expect(sendingDuringCall).toBe('climate')
  })

  it('clears lastResult when a new command starts', async () => {
    sendCommandMock.mockResolvedValue(undefined)
    const { send, lastResult } = useVehicleCommand()
    await send('VIN1', 'lock', 'True')
    expect(lastResult.value?.ok).toBe(true)

    let resultDuringSecondCall: typeof lastResult.value = undefined as never
    sendCommandMock.mockImplementation(async () => {
      resultDuringSecondCall = lastResult.value
    })
    await send('VIN1', 'find-my-car', 'activate')
    expect(resultDuringSecondCall).toBeNull()
  })

  it('passes vin, command and value through to the API', async () => {
    sendCommandMock.mockResolvedValue(undefined)
    const { send } = useVehicleCommand()
    await send('MYVIN', 'charge-limit', '16A')
    expect(sendCommandMock).toHaveBeenCalledWith('MYVIN', 'charge-limit', '16A')
  })

  it('blocks re-sending a command while it is pending', async () => {
    sendCommandMock.mockResolvedValue(undefined)
    const { send } = useVehicleCommand()
    await send('VIN1', 'lock', 'True')
    await send('VIN1', 'lock', 'False')
    expect(sendCommandMock).toHaveBeenCalledTimes(1)
  })

  // Rather than the waiting line simply going away, as if it had worked.
  it('stops waiting after 45 seconds, and says nothing answered', async () => {
    sendCommandMock.mockResolvedValue(undefined)
    const { send, isPending, lastResult } = useVehicleCommand()
    await send('VIN1', 'lock', 'True')

    vi.advanceTimersByTime(45_000)

    expect(isPending('lock')).toBe(false)
    expect(lastResult.value).toEqual({ key: 'lock', ok: true, detail: null, noAnswer: true })
  })

  it('leaves a later command its own result when an earlier one times out', async () => {
    sendCommandMock.mockResolvedValue(undefined)
    const { send, lastResult } = useVehicleCommand()
    await send('VIN1', 'lock', 'True')
    vi.advanceTimersByTime(20_000)
    await send('VIN1', 'boot', 'false')

    vi.advanceTimersByTime(25_000)

    expect(lastResult.value).toEqual({ key: 'boot', ok: true, detail: null })
  })

  describe('isConfirmed', () => {
    it('is confirmed once telemetry shows the change', async () => {
      sendCommandMock.mockResolvedValue(undefined)
      const store = useVehicleStore()
      const { send, isPending } = useVehicleCommand()
      const onConfirmed = vi.fn<() => void>()
      await send('VIN1', 'lock', 'True', { isConfirmed: (s) => s.isLocked === true, onConfirmed })

      store.applyLiveStatus(makeSnapshot({ isLocked: false }))
      await nextTick()
      expect(isPending('lock')).toBe(true)
      expect(onConfirmed).not.toHaveBeenCalled()

      store.applyLiveStatus(makeSnapshot({ isLocked: true }))
      await nextTick()
      expect(isPending('lock')).toBe(false)
      expect(onConfirmed).toHaveBeenCalledTimes(1)
    })

    it('still clears pending via timeout when isConfirmed is provided', async () => {
      sendCommandMock.mockResolvedValue(undefined)
      const { send, isPending } = useVehicleCommand()

      await send('VIN1', 'lock', 'True', { isConfirmed: (s) => s.isLocked === true })
      expect(isPending('lock')).toBe(true)

      vi.advanceTimersByTime(45_000)
      expect(isPending('lock')).toBe(false)
    })
  })

  // The API pushes the gateway's answer through the vehicle store, as App.vue does for SignalR.
  describe('gateway answers', () => {
    function answer(command: string, success: boolean, detail: string | null = null) {
      useVehicleStore().applyCommandResult({ command, success, detail })
    }

    beforeEach(() => {
      sendCommandMock.mockResolvedValue(undefined)
    })

    it('clears pending and reports the reason when the car refuses', async () => {
      const onRejected = vi.fn<() => void>()
      const { send, isPending, lastResult } = useVehicleCommand()
      await send('VIN1', 'lock', 'True', { onRejected })

      answer('lock', false, 'vehicle is not online')

      expect(isPending('lock')).toBe(false)
      expect(lastResult.value).toEqual({ key: 'lock', ok: false, detail: 'vehicle is not online' })
      expect(onRejected).toHaveBeenCalledTimes(1)
    })

    it('settles a command without a telemetry check as soon as the car carried it out', async () => {
      const onConfirmed = vi.fn<() => void>()
      const { send, isPending, lastResult } = useVehicleCommand()
      await send('VIN1', 'find-my-car', 'activate', { onConfirmed })

      answer('find-my-car', true)

      expect(isPending('find-my-car')).toBe(false)
      expect(lastResult.value?.ok).toBe(true)
      expect(onConfirmed).toHaveBeenCalledTimes(1)
    })

    // Success means the car did it, but the card shows telemetry, which catches up a little later.
    it('keeps a command with a telemetry check pending until telemetry shows it', async () => {
      const store = useVehicleStore()
      const onConfirmed = vi.fn<() => void>()
      const { send, isPending } = useVehicleCommand()
      await send('VIN1', 'lock', 'True', { isConfirmed: (s) => s.isLocked === true, onConfirmed })

      answer('lock', true)
      expect(isPending('lock')).toBe(true)
      expect(onConfirmed).not.toHaveBeenCalled()

      store.applyLiveStatus(makeSnapshot({ isLocked: true }))
      await nextTick()
      expect(isPending('lock')).toBe(false)
      expect(onConfirmed).toHaveBeenCalledTimes(1)
    })

    // How far it got, for the line under the controls, and the moment a card may show the new state.
    it('tells sent from carried out, and calls onAccepted when the car carried it out', async () => {
      const onAccepted = vi.fn<() => void>()
      const { send, pendingState } = useVehicleCommand()
      await send('VIN1', 'lock', 'True', { isConfirmed: (s) => s.isLocked === true, onAccepted })
      expect(pendingState('lock')).toBe('sent')
      expect(pendingState('boot')).toBeNull()

      answer('lock', true)

      expect(pendingState('lock')).toBe('accepted')
      expect(onAccepted).toHaveBeenCalledTimes(1)
    })

    // The car did it; only its status is late. Not "no answer".
    it('gives up on a carried-out command quietly when telemetry stays behind', async () => {
      const { send, lastResult, isPending } = useVehicleCommand()
      await send('VIN1', 'lock', 'True', { isConfirmed: (s) => s.isLocked === true })
      answer('lock', true)

      vi.advanceTimersByTime(45_000)

      expect(isPending('lock')).toBe(false)
      expect(lastResult.value?.noAnswer).toBeUndefined()
    })

    // The gateway is free as soon as it answers, so a batch need not wait for telemetry.
    it('lets waitUntilSettled continue once the car carried the command out', async () => {
      const { send, waitUntilSettled } = useVehicleCommand()
      await send('VIN1', 'climate', 'on', { isConfirmed: (s) => s.climateOn === true })
      const settled = vi.fn<() => void>()
      void waitUntilSettled('climate').then(settled)

      await nextTick()
      expect(settled).not.toHaveBeenCalled()

      answer('climate', true)
      await vi.waitFor(() => expect(settled).toHaveBeenCalled())
    })

    it('lets waitUntilSettled continue once the car refused the command', async () => {
      const { send, waitUntilSettled } = useVehicleCommand()
      await send('VIN1', 'climate', 'on', { isConfirmed: (s) => s.climateOn === true })
      const settled = vi.fn<() => void>()
      void waitUntilSettled('climate').then(settled)

      answer('climate', false, 'vehicle is not online')
      await vi.waitFor(() => expect(settled).toHaveBeenCalled())
    })

    // An answer names a command, not a request: another tab's lock, say, is not this one's.
    it('ignores an answer for a command it is not waiting on', async () => {
      const { send, isPending, lastResult } = useVehicleCommand()
      await send('VIN1', 'lock', 'True')

      answer('climate', false, 'vehicle is not online')

      expect(isPending('lock')).toBe(true)
      expect(lastResult.value).toEqual({ key: 'lock', ok: true, detail: null })
    })

    it('ignores an answer arriving after the command was given up on', async () => {
      const onRejected = vi.fn<() => void>()
      const { send, lastResult } = useVehicleCommand()
      await send('VIN1', 'lock', 'True', { onRejected })
      vi.advanceTimersByTime(45_000)

      answer('lock', false, 'too late')

      expect(onRejected).not.toHaveBeenCalled()
      expect(lastResult.value?.ok).toBe(true)
    })

    it('ignores a second answer for a command already answered', async () => {
      const { send, lastResult } = useVehicleCommand()
      await send('VIN1', 'lock', 'True', { isConfirmed: (s) => s.isLocked === true })

      answer('lock', true)
      answer('lock', false, 'stale')

      expect(lastResult.value?.ok).toBe(true)
    })

    // SignalR can deliver several messages in one frame, so two answers can land in one tick.
    it('applies every answer arriving in the same tick', async () => {
      const { send, isPending } = useVehicleCommand()
      await send('VIN1', 'lock', 'True')
      await send('VIN1', 'find-my-car', 'activate')

      answer('lock', true)
      answer('find-my-car', true)

      expect(isPending('lock')).toBe(false)
      expect(isPending('find-my-car')).toBe(false)
    })
  })

  describe('what the phone says', () => {
    const DONE = [expect.any(Array)]
    const FAILED = [expect.any(Number)]
    const isConfirmed = (s: TelemetrySnapshot) => s.isLocked === true

    function answer(command: string, success: boolean) {
      useVehicleStore().applyCommandResult({ command, success, detail: null })
    }

    async function showLocked() {
      useVehicleStore().applyLiveStatus(makeSnapshot({ isLocked: true }))
      await nextTick()
    }

    beforeEach(() => {
      sendCommandMock.mockResolvedValue(undefined)
    })
    afterEach(removeVibrate)

    it('says done once, when the car carried it out and not again when telemetry shows it', async () => {
      const vibrate = stubVibrate()
      const { send } = useVehicleCommand()
      await send('VIN1', 'lock', 'True', { isConfirmed })
      expect(vibrate).not.toHaveBeenCalled()

      answer('lock', true)
      await showLocked()

      expect(vibrate.mock.calls).toEqual([DONE])
    })

    it('says done once when telemetry is ahead of the answer', async () => {
      const vibrate = stubVibrate()
      const { send } = useVehicleCommand()
      await send('VIN1', 'lock', 'True', { isConfirmed })

      await showLocked()
      answer('lock', true)

      expect(vibrate.mock.calls).toEqual([DONE])
    })

    it('says failed when the car refuses', async () => {
      const vibrate = stubVibrate()
      const { send } = useVehicleCommand()
      await send('VIN1', 'lock', 'True')

      answer('lock', false)

      expect(vibrate.mock.calls).toEqual([FAILED])
    })

    it('says failed when nobody answers', async () => {
      const vibrate = stubVibrate()
      const { send } = useVehicleCommand()
      await send('VIN1', 'lock', 'True')

      vi.advanceTimersByTime(45_000)

      expect(vibrate.mock.calls).toEqual([FAILED])
    })

    it('says failed when the command could not be sent', async () => {
      const vibrate = stubVibrate()
      sendCommandMock.mockRejectedValue(new Error('API error'))

      await useVehicleCommand().send('VIN1', 'lock', 'True')

      expect(vibrate.mock.calls).toEqual([FAILED])
    })

    it('keeps the success of a batch for its last command, and no failure', async () => {
      const vibrate = stubVibrate()
      const { send } = useVehicleCommand()

      await send('VIN1', 'seat-left', '1', { moreToCome: true })
      answer('seat-left', true)
      expect(vibrate).not.toHaveBeenCalled()

      await send('VIN1', 'seat-right', '1', { moreToCome: true })
      answer('seat-right', false)
      expect(vibrate.mock.calls).toEqual([FAILED])

      await send('VIN1', 'climate', 'on')
      answer('climate', true)
      expect(vibrate.mock.calls).toEqual([FAILED, DONE])
    })

    // The card hears no answer once it is gone, so its wait would always end in failure.
    it('says nothing for a card that was left before the request was through', async () => {
      const vibrate = stubVibrate()
      let sent!: () => void
      sendCommandMock.mockReturnValue(new Promise<void>((resolve) => (sent = resolve)))
      let command!: ReturnType<typeof useVehicleCommand>
      const card = mount(
        defineComponent(() => {
          command = useVehicleCommand()
          return () => null
        }),
      )

      const sending = command.send('VIN1', 'lock', 'True')
      card.unmount()
      sent()
      await sending
      vi.advanceTimersByTime(45_000)

      expect(vibrate).not.toHaveBeenCalled()
    })
  })

  // The store's anySending turns the favicon orange. The POST returns at once, so it has to
  // count a command until the gateway answers it, not only while the request is out.
  describe('busy count', () => {
    function answer(command: string, success: boolean) {
      useVehicleStore().applyCommandResult({ command, success, detail: null })
    }

    beforeEach(() => {
      sendCommandMock.mockResolvedValue(undefined)
    })

    it('stays busy after the request until the gateway answers', async () => {
      const store = useVehicleStore()
      const { send } = useVehicleCommand()
      await send('VIN1', 'refresh', 'force')
      expect(store.anySending).toBe(true)

      answer('refresh', true)
      expect(store.anySending).toBe(false)
    })

    it('stops being busy when the car refuses', async () => {
      const store = useVehicleStore()
      const { send } = useVehicleCommand()
      await send('VIN1', 'lock', 'True')
      answer('lock', false)
      expect(store.anySending).toBe(false)
    })

    it('stops being busy once the car carried out a command telemetry still has to show', async () => {
      const store = useVehicleStore()
      const { send } = useVehicleCommand()
      await send('VIN1', 'lock', 'True', { isConfirmed: (s) => s.isLocked === true })
      answer('lock', true)
      expect(store.anySending).toBe(false)
    })

    it('stops being busy when nothing answered before the timeout', async () => {
      const store = useVehicleStore()
      const { send } = useVehicleCommand()
      await send('VIN1', 'refresh', 'force')
      vi.advanceTimersByTime(45_000)
      expect(store.anySending).toBe(false)
    })

    it('is not busy after a request that failed', async () => {
      sendCommandMock.mockRejectedValue(new Error('offline'))
      const store = useVehicleStore()
      const { send } = useVehicleCommand()
      await send('VIN1', 'refresh', 'force')
      expect(store.anySending).toBe(false)
    })

    it('counts each command once, across instances', async () => {
      const store = useVehicleStore()
      const first = useVehicleCommand()
      const second = useVehicleCommand()
      await first.send('VIN1', 'refresh', 'force')
      vi.advanceTimersByTime(20_000)
      await second.send('VIN1', 'refresh', 'force')
      expect(store.awaitingAnswer).toEqual(['refresh', 'refresh'])

      // The first gives up; the second is still waiting for its answer.
      vi.advanceTimersByTime(25_000)
      expect(store.awaitingAnswer).toEqual(['refresh'])
      expect(store.refreshing).toBe(true)
    })

    // What turns the Refresh icon and runs the line under a phone's top bar.
    it('refreshes from the press until the gateway answers', async () => {
      const store = useVehicleStore()
      const { send } = useVehicleCommand()
      expect(store.refreshing).toBe(false)

      const request = send('VIN1', 'refresh', 'force')
      expect(store.refreshing).toBe(true)
      await request
      expect(store.refreshing).toBe(true)

      answer('refresh', true)
      expect(store.refreshing).toBe(false)
    })

    it('does not refresh for another command', async () => {
      const store = useVehicleStore()
      const { send } = useVehicleCommand()
      const request = send('VIN1', 'lock', 'True')
      expect(store.refreshing).toBe(false)
      await request
      expect(store.refreshing).toBe(false)
    })
  })
})
