<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useUiSettingsStore } from '@/stores/settingsUi'
import {
  AUTO_AVATAR_COLOR,
  AVATAR_COLORS,
  AVATAR_COLOR_SETTINGS,
  CUSTOM_AVATAR_COLOR,
  avatarColorFor,
  avatarPaint,
  resolveAvatarPaint,
} from '@/utils/avatar'
import SettingsToggle from './SettingsToggle.vue'
import ColorSwatches, { type SwatchChoice } from './ColorSwatches.vue'
import UserAvatar from './UserAvatar.vue'

// The avatar's colour, chosen as the car's is (CarColorPicker): the colour the name gives, one of
// the palette, or the user's own from a colour well.

const props = defineProps<{ name: string }>()

const { t } = useI18n()
const settings = useUiSettingsStore()

const customActive = computed(() => settings.avatarColor === CUSTOM_AVATAR_COLOR)

const choices = computed((): SwatchChoice[] => [
  // Automatic shows the colour the name gives, so it is clear what it means.
  {
    id: AUTO_AVATAR_COLOR,
    label: t('account.colors.auto'),
    paint: { primary: avatarPaint(avatarColorFor(props.name)) },
    icon: 'wand-magic-sparkles',
  },
  ...AVATAR_COLORS.map((c) => ({
    id: c.id,
    label: t(`account.colors.${c.id}`),
    paint: { primary: c.color },
  })),
  {
    id: CUSTOM_AVATAR_COLOR,
    label: t('account.colors.custom'),
    paint: settings.avatarCustomColor ? { primary: settings.avatarCustomColor } : null,
    icon: 'palette',
  },
])

/**
 * Picks a colour. The user's own chosen for the first time starts from the colour on screen, so
 * the colour well opens on the avatar as it looks rather than on black.
 */
function choose(id: string) {
  const setting = AVATAR_COLOR_SETTINGS.find((s) => s === id)
  if (!setting) return
  if (setting === CUSTOM_AVATAR_COLOR && !settings.avatarCustomColor) {
    settings.avatarCustomColor = resolveAvatarPaint(settings.avatarColor, null, props.name)
  }
  settings.avatarColor = setting
}

// Written on every move of the picker, so the avatar follows it; the save waits for the burst
// to end.
function setCustomColor(event: Event) {
  settings.avatarCustomColor = (event.target as HTMLInputElement).value
}
</script>

<template>
  <SettingsToggle
    class="settings-toggle--select"
    :label="t('account.avatarColor')"
    :desc="t('account.avatarColorDesc')"
  >
    <template #control>
      <div class="car-color-picker">
        <ColorSwatches
          :choices="choices"
          :chosen="settings.avatarColor"
          :label="t('account.avatarColor')"
          @choose="choose"
        />
        <div v-if="customActive" class="car-color-custom">
          <UserAvatar :name="name" large />
          <div class="car-color-custom__fields">
            <label class="car-color-custom__field">
              <input
                type="color"
                class="car-color-input"
                :value="settings.avatarCustomColor ?? ''"
                @input="setCustomColor"
              />
              {{ t('account.customColor') }}
            </label>
          </div>
        </div>
      </div>
    </template>
  </SettingsToggle>
</template>
