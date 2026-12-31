<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useNewYear } from '@/composables/useNewYear'
import { useFireworksStore } from '@/stores/fireworks'
import { formatCountdown } from '@/utils/newYear'

// In the menu: counts down to the new year in December, wishes a happy one in January, and sets
// off fireworks all year round.
const { t } = useI18n()
const fireworks = useFireworksStore()
const newYear = useNewYear()

const text = computed(() => {
  const at = newYear.value
  switch (at.phase) {
    case 'days':
      return t('fireworks.days', { year: at.year, n: at.days }, at.days)
    case 'countdown':
      return t('fireworks.countdown', { year: at.year, time: formatCountdown(at.seconds) })
    case 'happy':
      return t('fireworks.happy', { year: at.year })
    default:
      return null
  }
})
</script>

<template>
  <button type="button" class="sidebar-action fireworks-btn" @click="fireworks.launch">
    <font-awesome-icon icon="champagne-glasses" aria-hidden="true" />
    <span v-if="text" class="fireworks-btn__text">
      {{ text }}<span class="visually-hidden">: {{ t('fireworks.launch') }}</span>
    </span>
    <span v-else>{{ t('fireworks.launch') }}</span>
  </button>
</template>
