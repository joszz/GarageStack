import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, nextTick, ref } from 'vue'
import { enableAutoUnmount, mount } from '@vue/test-utils'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en.json'
import { ApiError } from '@/services/apiCore'
import { provideSettingsDrafts, useSettingsDraft } from '../useSettingsDrafts'

enableAutoUnmount(afterEach)

function draft() {
  const changed = ref(false)
  return {
    changed,
    save: vi.fn<() => Promise<void>>(async () => {
      changed.value = false
    }),
    reset: vi.fn<() => void>(() => {
      changed.value = false
    }),
  }
}

function render() {
  const first = draft()
  const second = draft()
  const showSecond = ref(true)
  let group!: ReturnType<typeof provideSettingsDrafts>
  const setting = (of: ReturnType<typeof draft>) =>
    defineComponent({
      setup() {
        useSettingsDraft(of)
        return () => h('div')
      },
    })
  const First = setting(first)
  const Second = setting(second)
  const Host = defineComponent({
    setup() {
      group = provideSettingsDrafts()
      return () => [h(First), showSecond.value ? h(Second) : null]
    },
  })
  const i18n = createI18n({ legacy: false, locale: 'en', messages: { en } })
  mount(Host, { global: { plugins: [i18n] } })
  return { group, first, second, showSecond }
}

const refused = new ApiError(400, '/api/settings', { code: 'vehicleSettings.tyreOrder' })
const reason = en.errors.codes.vehicleSettings.tyreOrder

describe('useSettingsDrafts', () => {
  it('saves only the drafts that changed, and says so', async () => {
    const { group, first, second } = render()
    expect(group.changed.value).toBe(false)

    second.changed.value = true
    expect(group.changed.value).toBe(true)
    await group.save()

    expect(first.save).not.toHaveBeenCalled()
    expect(second.save).toHaveBeenCalledOnce()
    expect(group.saved.value).toBe(true)
    expect(group.changed.value).toBe(false)
  })

  it('saves the others when one is refused, and keeps that one with its reason', async () => {
    const { group, first, second } = render()
    first.changed.value = true
    second.changed.value = true
    first.save.mockRejectedValue(refused)

    await group.save()

    expect(second.save).toHaveBeenCalledOnce()
    expect(group.changed.value).toBe(true)
    expect(group.saved.value).toBe(false)
    expect(group.busy.value).toBe(false)
    expect(group.errors.value).toEqual([reason])
  })

  it('gives a reason two drafts share once, and drops it once nothing is changed', async () => {
    const { group, first, second } = render()
    first.changed.value = true
    second.changed.value = true
    first.save.mockRejectedValue(refused)
    second.save.mockRejectedValue(refused)

    await group.save()
    expect(group.errors.value).toEqual([reason])

    first.changed.value = false
    second.changed.value = false
    await nextTick()
    expect(group.errors.value).toEqual([])
  })

  it('does not save twice at once', async () => {
    const { group, first } = render()
    first.changed.value = true

    await Promise.all([group.save(), group.save()])

    expect(first.save).toHaveBeenCalledOnce()
  })

  it('puts every draft back on reset', () => {
    const { group, first, second } = render()
    first.changed.value = true

    group.reset()

    expect(first.reset).toHaveBeenCalledOnce()
    expect(second.reset).toHaveBeenCalledOnce()
    expect(group.changed.value).toBe(false)
  })

  it('forgets a draft whose setting is gone', async () => {
    const { group, second, showSecond } = render()
    second.changed.value = true

    showSecond.value = false
    await nextTick()

    expect(group.changed.value).toBe(false)
  })
})
