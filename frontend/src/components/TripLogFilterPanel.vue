<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { currentMonthPeriod, isSamePeriod, type TripLogPeriod } from '@/utils/tripLog'
import ToolbarPanel from './ToolbarPanel.vue'
import SettingsToggle from './SettingsToggle.vue'
import TripLogPeriodFields from './TripLogPeriodFields.vue'

// What narrows the trip log, behind the header's filters button as on the map and statistics:
// the month or year it covers, whether the hidden trips are listed too, and whether only the
// starred ones are.
const period = defineModel<TripLogPeriod>('period', { required: true })
const showHidden = defineModel<boolean>('showHidden', { required: true })
const onlyFavourites = defineModel<boolean>('onlyFavourites', { required: true })

const props = defineProps<{
  /** How many trips in the period are hidden; the switch is left out while there are none. */
  hiddenCount: number
  /**
   * How many trips in the period are starred. The switch is left out while there are none,
   * unless it is on, so it can still be switched off once the last star is gone.
   */
  favouriteCount: number
}>()

const { t } = useI18n()

// The badge on the button: the period counts once it is not the month the page opens on.
const activeCount = computed(() => {
  const active = [
    !isSamePeriod(period.value, currentMonthPeriod()),
    showHidden.value && props.hiddenCount > 0,
    onlyFavourites.value,
  ]
  return active.filter(Boolean).length
})
</script>

<template>
  <ToolbarPanel :count="activeCount">
    <SettingsToggle
      class="settings-toggle--stacked"
      :label="t('tripLog.filter.period')"
      :desc="t('tripLog.filter.periodDesc')"
      icon="calendar-check"
    >
      <template #control>
        <TripLogPeriodFields v-model="period" />
      </template>
    </SettingsToggle>
    <SettingsToggle
      v-if="hiddenCount > 0"
      v-model="showHidden"
      :label="t('tripLog.showHidden', hiddenCount)"
      :desc="t('tripLog.filter.hiddenDesc')"
      icon="eye-slash"
    />
    <SettingsToggle
      v-if="favouriteCount > 0 || onlyFavourites"
      v-model="onlyFavourites"
      :label="t('tripLog.onlyFavourites', favouriteCount)"
      :desc="t('tripLog.filter.favouritesDesc')"
      icon="star"
    />
  </ToolbarPanel>
</template>
