import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { RdwStatus } from '@/services/rdwApi'
import type { Vehicle } from '@/services/vehicleApi'
import { useRdwStore } from '@/stores/rdw'
import { useVehicleStore } from '@/stores/vehicle'
import { withSettingsDrafts } from '@/composables/__tests__/settingsDraftsHost'
import LicensePlateSetting from '../LicensePlateSetting.vue'

enableAutoUnmount(afterEach)

const VIN = 'FAKEVN00000000001'
let pinia: Pinia

beforeEach(() => {
  pinia = createPinia()
  setActivePinia(pinia)
  useVehicleStore(pinia).vehicles = [{ id: 1, vin: VIN } as Vehicle]
})

async function render(licensePlate: string | null) {
  const rdw = useRdwStore(pinia)
  const statusWith = (plate: string | null) => ({ licensePlate: plate }) as RdwStatus
  rdw.status = statusWith(licensePlate)
  const setLicensePlate = vi
    .spyOn(rdw, 'setLicensePlate')
    .mockImplementation(async (_vin, plate) => {
      rdw.status = statusWith(plate.replace(/-/g, '') || null)
    })
  const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
  const { host, drafts } = withSettingsDrafts(LicensePlateSetting)
  const wrapper = mount(host, { global: { plugins: [pinia, i18n] } })
  await flushPromises()
  return { wrapper, drafts: drafts(), setLicensePlate, input: wrapper.get('input') }
}

describe('LicensePlateSetting', () => {
  it('waits for the Save around it', async () => {
    const { drafts, setLicensePlate, input } = await render(null)

    await input.setValue('AB-123-C')
    expect(drafts.changed.value).toBe(true)
    expect(setLicensePlate).not.toHaveBeenCalled()

    await drafts.save()
    expect(setLicensePlate).toHaveBeenCalledOnce()
    expect(drafts.changed.value).toBe(false)
  })

  it('empties the field on Remove, and removes the plate once saved', async () => {
    const { wrapper, drafts, setLicensePlate, input } = await render('AB123C')

    await wrapper.get('button').trigger('click')
    expect(input.element.value).toBe('')
    expect(setLicensePlate).not.toHaveBeenCalled()

    await drafts.save()
    await flushPromises()
    expect(setLicensePlate).toHaveBeenCalledExactlyOnceWith(VIN, '')
    expect(wrapper.find('button').exists()).toBe(false)
  })

  it('puts the saved plate back on undo', async () => {
    const { wrapper, drafts, input } = await render('AB123C')

    await wrapper.get('button').trigger('click')
    drafts.reset()
    await flushPromises()

    expect(input.element.value).toBe('AB-123-C')
  })
})
