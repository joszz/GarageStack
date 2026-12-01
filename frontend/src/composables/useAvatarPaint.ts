import { computed, watch } from 'vue'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { initialsColorOn, resolveAvatarPaint } from '@/utils/avatar'

/**
 * Paints the signed-in account's avatars: the colour, and initials that stand out on it, kept on
 * the document as --avatar-bg and --avatar-fg, as the car's paints are. Every avatar on the page
 * is that account's, so one pair serves them all.
 */
export function useAvatarPaint(name: () => string) {
  const settings = useUiSettingsStore()
  const paint = computed(() =>
    resolveAvatarPaint(settings.avatarColor, settings.avatarCustomColor, name()),
  )

  watch(
    paint,
    (color) => {
      const root = document.documentElement.style
      root.setProperty('--avatar-bg', color)
      root.setProperty('--avatar-fg', initialsColorOn(color))
    },
    { immediate: true },
  )

  return paint
}
