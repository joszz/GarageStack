<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { initialsOf, resolveAvatarColor } from '@/utils/avatar'

// The account's initials in a circle of its colour; the user icon for a name without a letter.
// Decoration only: the name always stands beside it.

const props = defineProps<{
  name: string
  large?: boolean
}>()

const { locale } = useI18n()
const settings = useUiSettingsStore()

const initials = computed(() => initialsOf(props.name, locale.value))
const color = computed(() => resolveAvatarColor(settings.avatarColor, props.name))
</script>

<template>
  <span
    class="user-avatar"
    :class="[`user-avatar--${color}`, { 'user-avatar--large': large }]"
    aria-hidden="true"
  >
    <template v-if="initials">{{ initials }}</template>
    <font-awesome-icon v-else icon="user" />
  </span>
</template>
