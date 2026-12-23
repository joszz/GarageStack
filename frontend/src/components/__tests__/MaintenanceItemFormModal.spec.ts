import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { MaintenanceItem } from '@/services/maintenanceApi'
import { maintenanceItem } from '@/services/__tests__/maintenanceFixtures'
import MaintenanceItemFormModal from '../MaintenanceItemFormModal.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

async function openForm(props: { item?: MaintenanceItem; suggestedName?: string } = {}) {
  const wrapper = mount(MaintenanceItemFormModal, {
    props: { open: false, vin: 'FAKEVN00000000001', item: null, ...props },
    global: {
      plugins: [i18n],
      stubs: { FontAwesomeIcon: true, DetailModal: { template: '<div><slot /></div>' } },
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

  it('suggests nothing while an item is edited', async () => {
    const wrapper = await openForm({ item: maintenanceItem({ name: 'Oil' }) })

    expect(name(wrapper)).toBe('Oil')
    expect(wrapper.find('.toggle-chip').exists()).toBe(false)
  })
})
