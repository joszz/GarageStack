<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useUnits } from '@/composables/useUnits'
import { FREEZING_C } from '@/utils/temperature'

// The temperature in the car and the one outside, beside the car between its tyre labels. Tapping
// either opens their history. A car that reports only one of the two shows that one, and one that
// sent the outside temperature without measuring it a dash.
// In whole degrees, which is enough at a glance: the climate card has the exact readings.
const props = defineProps<{
  interior: number | null
  exterior: number | null
  exteriorUnmeasured?: boolean
}>()
defineEmits<{ select: [] }>()

const { t } = useI18n()
const units = useUnits()

const degrees = (celsius: number | null) =>
  units.value.measure('temperature', celsius, { decimals: 0 })

const readouts = computed(() => {
  const freezing = props.exterior !== null && Math.round(props.exterior) <= FREEZING_C
  return [
    {
      id: 'interior',
      icon: 'thermometer-half',
      label: t('vehicle.temperature.inside'),
      reading: degrees(props.interior),
      freezing: false,
      unmeasured: false,
    },
    {
      id: 'exterior',
      icon: freezing ? 'snowflake' : 'temperature-low',
      label: t('vehicle.temperature.outside'),
      reading: degrees(props.exterior),
      freezing,
      unmeasured: props.exteriorUnmeasured && props.exterior === null,
    },
  ].filter(({ reading, unmeasured }) => reading !== null || unmeasured)
})
</script>

<template>
  <button
    v-for="{ id, icon, label, reading, freezing } in readouts"
    :key="id"
    type="button"
    class="diagram-temperature"
    :class="[`diagram-temperature--${id}`, { 'diagram-temperature--freezing': freezing }]"
    :aria-label="
      t('temperatureHistory.open', {
        place: label,
        reading: reading ? `${reading.value} ${reading.unit}` : t('vehicle.temperature.noReading'),
      })
    "
    @click="$emit('select')"
  >
    <span class="diagram-temperature__label">
      <font-awesome-icon :icon="icon" aria-hidden="true" />
      {{ label }}
    </span>
    <span class="diagram-temperature__value">
      <template v-if="reading">
        {{ reading.value }}
        <span class="diagram-temperature__unit">{{ reading.unit }}</span>
      </template>
      <template v-else>
        <span aria-hidden="true">-</span>
        <span class="visually-hidden">{{ t('vehicle.temperature.noReading') }}</span>
      </template>
    </span>
  </button>
</template>
