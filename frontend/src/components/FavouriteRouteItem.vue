<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import type { FavouriteRoute } from '@/services/favouriteRoutesApi'
import { formatDurationMs } from '@/utils/tripRows'
import { useUnits } from '@/composables/useUnits'

const props = defineProps<{
  route: FavouriteRoute
  /** The route the detail shows. */
  selected: boolean
}>()

/** Asks for this route's detail: beside the list, or in a dialog on a narrower screen. */
const emit = defineEmits<{ (e: 'select'): void }>()

const { t } = useI18n()
const units = useUnits()

const typical = computed(() => {
  const seconds = props.route.summary.typicalSeconds
  return seconds === null ? null : formatDurationMs(seconds * 1000, t)
})
const distance = computed(() =>
  units.value.format('distance', props.route.summary.typicalDistanceKm),
)
</script>

<template>
  <li class="list-row favourite-route-item" :class="{ 'list-row--selected': selected }">
    <!-- Laid out as a trip log row: the name on the first line with how often it was driven, the
         usual time on the right, and the usual distance below. The detail has the rest. -->
    <button type="button" class="list-row__select" :aria-pressed="selected" @click="emit('select')">
      <span class="list-row__icon badge badge-info" aria-hidden="true">
        <font-awesome-icon :icon="route.bothWays ? 'right-left' : 'route'" />
      </span>

      <span class="list-row__when">
        <span class="list-row__date favourite-route-item__name">{{ route.name }}</span>
        <span class="list-row__pill text-xs">{{ t('routes.runs', route.summary.runs) }}</span>
      </span>

      <span v-if="typical" class="list-row__value" :title="t('routes.typical')">{{ typical }}</span>

      <span v-if="distance" class="list-row__line text-xs text-muted">
        {{ t('routes.usually', { distance }) }}
      </span>

      <font-awesome-icon icon="chevron-right" class="list-row__chevron" aria-hidden="true" />
    </button>
  </li>
</template>
