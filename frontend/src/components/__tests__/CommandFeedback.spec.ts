import { describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import type { CommandOutcome, PendingState } from '@/composables/useVehicleCommand'
import CommandFeedback from '../CommandFeedback.vue'

const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })

function mountLine(pending: PendingState | null, lastResult: CommandOutcome | null = null) {
  return mount(CommandFeedback, {
    props: { command: 'lock', pending, lastResult },
    global: { plugins: [i18n], stubs: { FontAwesomeIcon: true } },
  })
}

describe('CommandFeedback', () => {
  it('says how far a pending command got', () => {
    expect(mountLine('sent').text()).toBe(en.control.pending)
    expect(mountLine('accepted').text()).toBe(en.control.accepted)
  })

  it('says when the car never answered, which is no failure', () => {
    const line = mountLine(null, { key: 'lock', ok: true, detail: null, noAnswer: true })

    expect(line.text()).toBe(en.control.noAnswer)
    expect(line.find('.text-warning').exists()).toBe(true)
    expect(line.find('.command-failure').exists()).toBe(false)
  })

  it('says why the car refused it', () => {
    const line = mountLine(null, { key: 'lock', ok: false, detail: 'vehicle is not online' })

    expect(line.text()).toContain(en.control.rejected)
    expect(line.text()).toContain('vehicle is not online')
  })

  it("says nothing about another command's result, or one that went through", () => {
    expect(mountLine(null, { key: 'boot', ok: true, detail: null, noAnswer: true }).text()).toBe('')
    expect(mountLine(null, { key: 'lock', ok: true, detail: null }).text()).toBe('')
  })
})
