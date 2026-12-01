import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { effectScope, nextTick, ref } from 'vue'
import { createPinia, setActivePinia } from 'pinia'
import { useAvatarPaint } from '../useAvatarPaint'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { avatarColorFor, avatarPaint } from '@/utils/avatar'

const paint = () => ({
  bg: document.documentElement.style.getPropertyValue('--avatar-bg'),
  fg: document.documentElement.style.getPropertyValue('--avatar-fg'),
})

let scope: ReturnType<typeof effectScope>

beforeEach(() => {
  localStorage.clear()
  setActivePinia(createPinia())
  scope = effectScope()
})

afterEach(() => {
  scope.stop()
  document.documentElement.style.removeProperty('--avatar-bg')
  document.documentElement.style.removeProperty('--avatar-fg')
})

describe('useAvatarPaint', () => {
  it("paints the avatars in the name's own colour, with white initials", () => {
    scope.run(() => useAvatarPaint(() => 'Jane Doe'))

    expect(paint()).toEqual({ bg: avatarPaint(avatarColorFor('Jane Doe')), fg: '#ffffff' })
  })

  it('follows a change of colour, and of the account signed in', async () => {
    const name = ref('Jane Doe')
    scope.run(() => useAvatarPaint(() => name.value))
    const settings = useUiSettingsStore()

    name.value = 'Someone Else'
    await nextTick()
    expect(paint().bg).toBe(avatarPaint(avatarColorFor('Someone Else')))

    settings.avatarCustomColor = '#ffcc00'
    settings.avatarColor = 'custom'
    await nextTick()
    // Dark initials on a pale colour, which would hide white ones.
    expect(paint()).toEqual({ bg: '#ffcc00', fg: '#111827' })
  })
})
