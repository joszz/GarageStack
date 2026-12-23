import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { RdwInfo } from '@/services/rdwApi'
import { rdwInfo, recall } from '@/services/__tests__/rdwFixtures'
import { useRdwStore } from '@/stores/rdw'
import RegistrationSection from '../RegistrationSection.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function mountWith(info: RdwInfo | null) {
  const store = useRdwStore()
  store.available = true
  store.status = { licensePlate: 'HPK98B', info }
  return mount(RegistrationSection, {
    global: {
      plugins: [i18n],
      stubs: {
        FontAwesomeIcon: true,
        DetailModal: {
          props: ['open'],
          template: '<div v-if="open" class="dialog"><slot /></div>',
        },
      },
    },
  })
}

beforeEach(() => setActivePinia(createPinia()))

describe('RegistrationSection', () => {
  it('shows the APK, the open recalls and the insurance, under the plate', () => {
    const wrapper = mountWith(rdwInfo())
    const [apk, recalls, insurance] = wrapper.findAll('.planner-row')

    expect(wrapper.get('.planner-section__summary').text()).toBe('HPK-98-B')
    expect(apk!.get('.badge-warning').text()).toBe('21 days left')
    expect(apk!.text()).toMatch(/November (9, )?2026/)
    expect(recalls!.classes()).toContain('planner-row--warns')
    expect(recalls!.text()).toContain('1 open recall')
    expect(recalls!.get('[lang="nl"]').text()).toBe(recall().defect)
    expect(insurance!.get('.badge-success').text()).toBe(en.rdw.insured)
  })

  it('is calm when there is nothing to repair, and red without insurance', () => {
    const [apk, recalls, insurance] = mountWith(
      rdwInfo({ apkDaysLeft: 200, recalls: [recall({ open: false })], wamInsured: false }),
    ).findAll('.planner-row')

    expect(apk!.find('.badge-success').exists()).toBe(true)
    expect(recalls!.classes()).not.toContain('planner-row--warns')
    expect(recalls!.text()).toContain(en.rdw.noOpenRecalls)
    expect(insurance!.get('.badge-danger').text()).toBe(en.rdw.notInsured)
  })

  it('says so when the plate is not looked up yet or not known', () => {
    expect(mountWith(null).get('.planner-row').text()).toContain(en.rdw.notLookedUp)
    expect(
      mountWith(rdwInfo({ found: false }))
        .get('.planner-row')
        .text(),
    ).toContain(en.rdw.plateUnknown)
  })

  it('opens everything the RDW says from a row', async () => {
    const wrapper = mountWith(rdwInfo())
    expect(wrapper.find('.dialog').exists()).toBe(false)

    await wrapper.get('.planner-row__main').trigger('click')

    expect(wrapper.get('.dialog').text()).toContain(recall().repair!)
  })
})
