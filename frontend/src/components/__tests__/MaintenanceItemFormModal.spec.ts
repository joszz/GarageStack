import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { MaintenanceItem } from '@/services/maintenanceApi'
import { maintenanceItem } from '@/services/__tests__/maintenanceFixtures'
import { useMaintenanceStore } from '@/stores/maintenance'
import MaintenanceItemFormModal from '../MaintenanceItemFormModal.vue'
import { DetailModalStub } from './stubs'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

enableAutoUnmount(afterEach)

async function openForm(props: { item?: MaintenanceItem; suggestedName?: string } = {}) {
  const wrapper = mount(MaintenanceItemFormModal, {
    attachTo: document.body,
    props: { open: false, vin: 'FAKEVN00000000001', item: null, ...props },
    global: {
      plugins: [i18n],
      stubs: { FontAwesomeIcon: true, DetailModal: DetailModalStub },
    },
  })
  await wrapper.setProps({ open: true })
  return wrapper
}

const name = (wrapper: Awaited<ReturnType<typeof openForm>>) =>
  wrapper.get<HTMLInputElement>('#maintenance-name').element.value

beforeEach(() => setActivePinia(createPinia()))

describe('MaintenanceItemFormModal', () => {
  it('fills in the name of a suggestion, and leaves how often to the driver', async () => {
    const wrapper = await openForm()
    expect(name(wrapper)).toBe('')

    const { brakeFluid } = en.maintenance.suggestions
    await wrapper
      .findAll('.toggle-chip')
      .find((chip) => chip.text() === brakeFluid)!
      .trigger('click')

    expect(name(wrapper)).toBe(brakeFluid)
    expect(wrapper.get<HTMLInputElement>('#maintenance-interval-months').element.value).toBe('')
  })

  it('opens with the name chosen in the planner', async () => {
    expect(name(await openForm({ suggestedName: 'Wiper blades' }))).toBe('Wiper blades')
  })

  // A form with several fields saves on Enter only through a submit button of its own, and this one
  // stands outside it, in the dialog's footer.
  it('saves through the submit button of its form', async () => {
    const create = vi.spyOn(useMaintenanceStore(), 'createItem').mockResolvedValue()
    const wrapper = await openForm()
    await wrapper.get('#maintenance-name').setValue('Oil change')
    await wrapper.get('#maintenance-interval-months').setValue(12)

    const save = wrapper.get<HTMLButtonElement>('button[type="submit"]')
    expect(save.element.form).toBe(wrapper.get('form').element)
    await save.trigger('click')
    await flushPromises()

    expect(create).toHaveBeenCalledOnce()
    expect(create.mock.calls[0]![1]).toMatchObject({ name: 'Oil change', intervalMonths: 12 })
    expect(wrapper.emitted('close')).toHaveLength(1)
  })

  it('sends no months once they are cleared, and still asks for one of the two', async () => {
    const update = vi.spyOn(useMaintenanceStore(), 'updateItem').mockResolvedValue()
    const wrapper = await openForm({
      item: maintenanceItem({ intervalKm: 15000, intervalMonths: 12 }),
    })
    await wrapper.get('#maintenance-interval-months').setValue('')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(update).toHaveBeenCalledOnce()
    expect(update.mock.calls[0]![2]).toMatchObject({ intervalKm: 15000, intervalMonths: null })

    update.mockClear()
    await wrapper.get('#maintenance-interval-km').setValue('')
    await wrapper.get('form').trigger('submit')
    await flushPromises()

    expect(update).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain(en.maintenance.form.validationIntervalRequired)
  })

  it('suggests nothing while an item is edited', async () => {
    const wrapper = await openForm({ item: maintenanceItem({ name: 'Oil' }) })

    expect(name(wrapper)).toBe('Oil')
    expect(wrapper.find('.toggle-chip').exists()).toBe(false)
  })
})
