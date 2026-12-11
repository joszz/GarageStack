import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import CopyField from '../CopyField.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function render(value: string) {
  return mount(CopyField, {
    props: { value, label: 'Calendar link' },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

describe('CopyField', () => {
  afterEach(() => vi.unstubAllGlobals())

  it('shows the value read-only, named for screen readers', () => {
    const input = render('gs_secret').get<HTMLInputElement>('input')

    expect(input.element.value).toBe('gs_secret')
    expect(input.attributes('readonly')).toBeDefined()
    expect(input.attributes('aria-label')).toBe('Calendar link')
  })

  it('copies the value and says so until the value changes', async () => {
    const writeText = vi.fn<(text: string) => Promise<void>>().mockResolvedValue()
    vi.stubGlobal('navigator', { clipboard: { writeText } })
    const wrapper = render('gs_secret')

    await wrapper.get('button').trigger('click')
    await flushPromises()

    expect(writeText).toHaveBeenCalledWith('gs_secret')
    expect(wrapper.get('button').text()).toBe(en.common.copied)

    await wrapper.setProps({ value: 'gs_other' })
    expect(wrapper.get('button').text()).toBe(en.common.copy)
  })

  // Plain HTTP has no clipboard: the field stays there to copy by hand.
  it('stays quiet when there is no clipboard', async () => {
    vi.stubGlobal('navigator', {
      clipboard: {
        writeText: vi.fn<(text: string) => Promise<void>>().mockRejectedValue(new Error('denied')),
      },
    })
    const wrapper = render('gs_secret')

    await wrapper.get('button').trigger('click')
    await flushPromises()

    expect(wrapper.get('button').text()).toBe(en.common.copy)
  })
})
