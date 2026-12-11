import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { enableAutoUnmount, flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia, type Pinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { AutoLock, AutoLockSettings } from '@/services/autoLockApi'
import { useUiSettingsStore } from '@/stores/settingsUi'
import AutoLockSetting from '../AutoLockSetting.vue'

enableAutoUnmount(afterEach)

const api = vi.hoisted(() => ({
  get: vi.fn<(vin: string) => Promise<AutoLock>>(),
  save: vi.fn<(vin: string, body: AutoLockSettings) => Promise<AutoLock>>(),
}))
vi.mock('@/services/autoLockApi', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/services/autoLockApi')>()),
  autoLockApi: api,
}))

const VIN = 'FAKEVN00000000001'

const off: AutoLock = {
  enabled: false,
  delayMinutes: 0,
  usePhone: false,
  phoneDistanceMeters: 150,
  lastRunAt: null,
  lastOutcome: null,
  lastTrigger: null,
  lastDetail: null,
}

const lockedLastNight: AutoLock = {
  ...off,
  enabled: true,
  lastRunAt: '2026-12-10T18:12:00Z',
  lastOutcome: 'locked',
  lastTrigger: 'polls',
}

let pinia: Pinia

beforeEach(() => {
  pinia = createPinia()
  setActivePinia(pinia)
  useUiSettingsStore(pinia).units.distance = 'km'
  api.get.mockReset()
  api.save.mockReset()
  api.save.mockImplementation(async (_vin, body) => ({ ...off, ...body }))
})

async function render(rule: AutoLock) {
  api.get.mockResolvedValue(rule)
  const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
  const wrapper = mount(AutoLockSetting, {
    props: { vin: VIN },
    global: { plugins: [pinia, i18n], stubs: { FontAwesomeIcon: true } },
  })
  await flushPromises()
  return wrapper
}

const sliders = (wrapper: Awaited<ReturnType<typeof render>>) =>
  wrapper.findAll<HTMLInputElement>('input[type=range]')

describe('AutoLockSetting', () => {
  it('reads the car rule, and offers when to lock only once it is switched on', async () => {
    const wrapper = await render(off)

    expect(api.get).toHaveBeenCalledWith(VIN)
    expect(wrapper.find<HTMLInputElement>('#settings-auto-lock').element.checked).toBe(false)
    expect(wrapper.find('form').exists()).toBe(false)
  })

  it('saves the switch at once', async () => {
    const wrapper = await render(off)

    await wrapper.find('#settings-auto-lock').setValue(true)
    await flushPromises()

    expect(api.save).toHaveBeenCalledWith(VIN, {
      enabled: true,
      delayMinutes: 0,
      usePhone: false,
      phoneDistanceMeters: 150,
    })
    expect(wrapper.find('form').exists()).toBe(true)
  })

  it('shows the phone distance only with the phone switched on, and saves the changes', async () => {
    const wrapper = await render(lockedLastNight)
    expect(sliders(wrapper)).toHaveLength(1)

    await sliders(wrapper)[0]!.setValue(15)
    await wrapper.find('#settings-auto-lock-phone').setValue(true)
    expect(sliders(wrapper)).toHaveLength(2)
    expect(wrapper.text()).toContain('15 minutes')
    expect(wrapper.text()).toContain('0.15 km')

    await wrapper.find('form').trigger('submit')
    await flushPromises()

    expect(api.save).toHaveBeenCalledWith(VIN, {
      enabled: true,
      delayMinutes: 15,
      usePhone: true,
      phoneDistanceMeters: 150,
    })
    expect(wrapper.text()).toContain(en.settings.autoLock.saved)
  })

  it('puts the changes back on undo', async () => {
    const wrapper = await render(lockedLastNight)

    await sliders(wrapper)[0]!.setValue(30)
    const undo = wrapper.findAll('button').find((b) => b.text() === en.settings.autoLock.undo)!
    await undo.trigger('click')

    expect(sliders(wrapper)[0]!.element.value).toBe('0')
    expect(api.save).not.toHaveBeenCalled()
  })

  it('says when it last locked the car, and why', async () => {
    const wrapper = await render(lockedLastNight)

    const line = wrapper.find('[data-test=auto-lock-last-run]').text()
    expect(line).toMatch(/^Last locked on .+, because the car kept reporting itself unlocked\.$/)
  })

  it('says when the car refused', async () => {
    const wrapper = await render({
      ...lockedLastNight,
      lastOutcome: 'failed',
      lastTrigger: 'phone',
    })

    expect(wrapper.find('[data-test=auto-lock-last-run]').text()).toContain(
      'because your phone moved away from it, but the car refused.',
    )
  })

  it('flips the switch back when saving fails', async () => {
    api.save.mockRejectedValue(new Error('offline'))
    const wrapper = await render(off)

    await wrapper.find('#settings-auto-lock').setValue(true)
    await flushPromises()

    expect(wrapper.find<HTMLInputElement>('#settings-auto-lock').element.checked).toBe(false)
    expect(wrapper.find('[role=alert]').exists()).toBe(true)
  })
})
