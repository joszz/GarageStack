import { afterEach, describe, it, expect, beforeEach, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import ClimateScheduleFormModal from '../ClimateScheduleFormModal.vue'
import { climateScheduleApi, type ClimateSchedule } from '@/services/climateScheduleApi'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { useVehicleStore } from '@/stores/vehicle'
import type { Vehicle } from '@/services/vehicleApi'
import { schedule } from '@/services/__tests__/climateScheduleFixtures'
import { DetailModalStub } from './stubs'
import {
  commutePlacesApi,
  type CommutePlace,
  type UsualDepartures,
} from '@/services/commutePlacesApi'

vi.mock('@/services/climateScheduleApi', () => ({
  climateScheduleApi: {
    list: vi.fn<() => Promise<ClimateSchedule[]>>().mockResolvedValue([]),
    create: vi.fn<() => Promise<ClimateSchedule>>(),
    update: vi.fn<() => Promise<ClimateSchedule>>(),
    delete: vi.fn<() => Promise<void>>().mockResolvedValue(undefined),
  },
}))

const savedPlaces = vi.hoisted(() => ({ list: [] as CommutePlace[] }))

vi.mock('@/services/commutePlacesApi', () => ({
  commutePlacesApi: {
    list: vi.fn<() => Promise<CommutePlace[]>>(() => Promise.resolve(savedPlaces.list)),
    departures: vi.fn<() => Promise<UsualDepartures>>(),
  },
}))

const HOME: CommutePlace = {
  id: 3,
  kind: 'home',
  label: null,
  purpose: null,
  latitude: 52.37,
  longitude: 4.89,
  radiusMeters: 250,
  notify: false,
  plugInBelowPercent: null,
}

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

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

enableAutoUnmount(afterEach)

async function openForm(existing: ClimateSchedule | null = null) {
  const wrapper = mount(ClimateScheduleFormModal, {
    // The save button submits the form it stands outside of, which takes a page around them.
    attachTo: document.body,
    props: { open: false, vin: 'FAKEVN00000000001', schedule: existing },
    global: { plugins: [i18n], stubs: { DetailModal: DetailModalStub, FontAwesomeIcon: true } },
  })
  // The form fills itself in when it opens.
  await wrapper.setProps({ open: true })
  return wrapper
}

function button(wrapper: Awaited<ReturnType<typeof openForm>>, label: string) {
  return wrapper.findAll('button').find((b) => b.text() === label)!
}

async function save(wrapper: Awaited<ReturnType<typeof openForm>>) {
  await button(wrapper, 'Save schedule').trigger('click')
  await flushPromises()
}

describe('ClimateScheduleFormModal', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    vi.clearAllMocks()
    vi.mocked(climateScheduleApi.create).mockResolvedValue(schedule())
    vi.mocked(climateScheduleApi.update).mockResolvedValue(schedule())
    vi.mocked(commutePlacesApi.departures).mockResolvedValue({ days: [] })
    carSettings.defaultMinutes = 10
    savedPlaces.list = []
  })

  describe('before the usual departure', () => {
    beforeEach(() => {
      savedPlaces.list = [HOME]
    })

    it('offers it only once the car has a saved place', async () => {
      savedPlaces.list = []
      const wrapper = await openForm()
      await flushPromises()

      expect(wrapper.text()).not.toContain('Before I usually leave')
    })

    it('starts from home, previews the routine and saves the lead time and place', async () => {
      vi.mocked(commutePlacesApi.departures).mockResolvedValue({
        days: [1, 2, 3, 4, 5].map((day) => ({ day: day as 1, time: '07:40' })),
      })
      const wrapper = await openForm()
      await flushPromises()

      await button(wrapper, 'Before I usually leave').trigger('click')
      await flushPromises()

      expect(wrapper.find('#climate-schedule-time').exists()).toBe(false)
      expect((wrapper.find('#climate-schedule-place').element as HTMLSelectElement).value).toBe('3')
      expect(commutePlacesApi.departures).toHaveBeenLastCalledWith(
        'FAKEVN00000000001',
        3,
        Intl.DateTimeFormat().resolvedOptions().timeZone,
      )
      expect(wrapper.text()).toContain('Usually leaves Home: Weekdays')
      await save(wrapper)

      const request = vi.mocked(climateScheduleApi.create).mock.calls[0]![1]
      expect(request.departureLeadMinutes).toBe(15)
      expect(request.placeId).toBe(3)
    })

    it('says when the place has no routine yet', async () => {
      const wrapper = await openForm(schedule({ departureLeadMinutes: 30, placeId: 3 }))
      await flushPromises()

      expect(wrapper.text()).toContain('No routine from Home yet')
      expect(wrapper.text()).toContain('30 min')
    })

    it('saves a set time again once switched back, without the place', async () => {
      const wrapper = await openForm(schedule({ departureLeadMinutes: 30, placeId: 3 }))
      await flushPromises()

      await button(wrapper, 'At a set time').trigger('click')
      await save(wrapper)

      const request = vi.mocked(climateScheduleApi.update).mock.calls[0]![2]
      expect(request.departureLeadMinutes).toBeNull()
      expect(request.placeId).toBeNull()
    })
  })

  it("starts a new schedule on the car's default length, and saves the one chosen", async () => {
    carSettings.defaultMinutes = 20
    const wrapper = await openForm()
    await flushPromises()

    expect(button(wrapper, '20 min').attributes('aria-pressed')).toBe('true')
    await button(wrapper, '40 min').trigger('click')
    await save(wrapper)

    expect(vi.mocked(climateScheduleApi.create).mock.calls[0]![1].durationMinutes).toBe(40)
  })

  it('keeps the length an existing schedule has', async () => {
    carSettings.defaultMinutes = 20
    const wrapper = await openForm(schedule({ durationMinutes: 30 }))
    await flushPromises()

    expect(button(wrapper, '30 min').attributes('aria-pressed')).toBe('true')
  })

  it('saves a new schedule in the browser time zone, with its days as ISO weekdays in order', async () => {
    const wrapper = await openForm()

    await button(wrapper, 'Sat').trigger('click')
    await button(wrapper, 'Mon').trigger('click')
    await save(wrapper)

    expect(climateScheduleApi.create).toHaveBeenCalledWith('FAKEVN00000000001', {
      name: null,
      enabled: true,
      startTime: '07:30',
      days: [2, 3, 4, 5, 6],
      timeZoneId: Intl.DateTimeFormat().resolvedOptions().timeZone,
      mode: 'on',
      temperatureC: 21,
      rearDefroster: false,
      seatLeftLevel: 0,
      seatRightLevel: 0,
      onlyBelowC: null,
      onlyAboveC: null,
      durationMinutes: 10,
      departureLeadMinutes: null,
      placeId: null,
    })
    expect(wrapper.emitted('close')).toHaveLength(1)
  })

  it('takes no temperature for fan only', async () => {
    const wrapper = await openForm()

    await button(wrapper, 'Fan only').trigger('click')

    expect(wrapper.text()).not.toContain('AC temperature')
  })

  it('saves an outside temperature typed in Fahrenheit as Celsius', async () => {
    useUiSettingsStore().units.temperature = 'fahrenheit'
    const wrapper = await openForm()

    await wrapper.find('#climate-schedule-condition').setValue(true)
    expect((wrapper.find('#climate-schedule-below').element as HTMLInputElement).value).toBe('41')
    await wrapper.find('#climate-schedule-below').setValue('32')
    await save(wrapper)

    const request = vi.mocked(climateScheduleApi.create).mock.calls[0]![1]
    expect(request.onlyBelowC).toBeCloseTo(0)
    expect(request.onlyAboveC).toBeNull()
  })

  it('keeps an edited schedule in its own time zone, and an untouched threshold exactly', async () => {
    useUiSettingsStore().units.temperature = 'fahrenheit'
    const tokyo = schedule({ id: 4, timeZoneId: 'Asia/Tokyo', onlyBelowC: 4.4 })
    const wrapper = await openForm(tokyo)

    expect(wrapper.text()).toContain('Runs on Asia/Tokyo time')
    await save(wrapper)

    const [, id, request] = vi.mocked(climateScheduleApi.update).mock.calls[0]!
    expect(id).toBe(4)
    expect(request.timeZoneId).toBe('Asia/Tokyo')
    expect(request.onlyBelowC).toBe(4.4)
  })

  it('refuses a condition without an outside temperature', async () => {
    const wrapper = await openForm()

    await wrapper.find('#climate-schedule-condition').setValue(true)
    await wrapper.find('#climate-schedule-below').setValue('')
    await save(wrapper)

    expect(climateScheduleApi.create).not.toHaveBeenCalled()
    expect(wrapper.find('[role="alert"]').text()).toBe('Enter at least one outside temperature.')
  })

  describe('seat heating', () => {
    const driverSeat = 'input[aria-label="Driver seat heat"]'

    function carWithSeats(seatHeatingMaxLevel: number) {
      useVehicleStore().vehicles = [{ vin: 'FAKEVN00000000001', seatHeatingMaxLevel } as Vehicle]
    }

    it('offers off and on for seats that only switch on and off, and saves a level above as on', async () => {
      carWithSeats(1)
      const wrapper = await openForm(schedule({ id: 5, seatLeftLevel: 3, seatRightLevel: 0 }))

      expect(wrapper.find(driverSeat).attributes('max')).toBe('1')
      await save(wrapper)

      expect(vi.mocked(climateScheduleApi.update).mock.calls[0]![2].seatLeftLevel).toBe(1)
    })

    it('offers no seat heating where MG offers none remotely, and clears the levels a schedule had', async () => {
      carWithSeats(0)
      const wrapper = await openForm(schedule({ id: 6, seatLeftLevel: 2, seatRightLevel: 2 }))

      expect(wrapper.find(driverSeat).exists()).toBe(false)
      await save(wrapper)

      const [, , request] = vi.mocked(climateScheduleApi.update).mock.calls[0]!
      expect([request.seatLeftLevel, request.seatRightLevel]).toEqual([0, 0])
    })
  })

  it('asks before deleting a schedule', async () => {
    const wrapper = await openForm(
      schedule({ id: 9, lastRunOutcome: 'failed', lastRunDetail: 'vehicle offline' }),
    )

    expect(wrapper.text()).toContain('Failed')
    expect(wrapper.text()).toContain('vehicle offline')
    await button(wrapper, 'Delete').trigger('click')
    expect(climateScheduleApi.delete).not.toHaveBeenCalled()

    await button(wrapper, 'Delete?').trigger('click')
    await flushPromises()

    expect(climateScheduleApi.delete).toHaveBeenCalledWith('FAKEVN00000000001', 9)
    expect(wrapper.emitted('close')).toHaveLength(1)
  })
})
