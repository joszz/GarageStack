<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { measureText } from '@/composables/useChargeSession'
import type { ChargingNow } from '@/composables/useChargingNow'

// The charge in words, above the car inside the charge ring: while charging the time left, large,
// with the power, AC or DC and when it will be done under it; without a time, the power. A charge
// that has stopped shows why instead: done, with what it added when known, or waiting. Text of its own rather
// than text in the diagram's SVG, so it keeps a readable size however small the diagram is drawn.
// Tapping it opens the details.
const props = defineProps<{ charge: ChargingNow; label: string }>()
defineEmits<{ select: [] }>()

const { t } = useI18n()

const ICONS = { charging: 'bolt', complete: 'check', idle: 'hourglass-half' } as const

// The large figure, or null to show the state's icon in its place.
const headline = computed(() => {
  const { remaining, power } = props.charge
  return remaining ?? (power ? measureText(power) : null)
})

// The line under it, beside the time it will be done.
const details = computed(() => {
  const c = props.charge
  if (c.state === 'idle') return t('vehicle.chargingNow.notCharging')
  if (c.state === 'complete') {
    return c.added
      ? t('vehicle.chargingNow.addedAmount', { amount: measureText(c.added) })
      : t('vehicle.chargingNow.complete')
  }
  // Without a time left the power is the headline already.
  const power = c.remaining && c.power ? measureText(c.power) : null
  return [power, c.kind].filter((part) => part).join(' \u00b7 ') || null
})

const readyAt = computed(() => (props.charge.state === 'charging' ? props.charge.readyAt : null))

// All the button shows, then what it does: the name replaces its text for a screen reader.
const name = computed(() =>
  [
    headline.value,
    details.value,
    readyAt.value && t('vehicle.chargingNow.readyAt', { time: readyAt.value }),
    props.label,
  ]
    .filter((part) => part)
    .join('. '),
)
</script>

<template>
  <button
    type="button"
    class="charge-readout"
    :class="{ 'charge-readout--stopped': !headline }"
    :aria-label="name"
    :title="label"
    @click="$emit('select')"
  >
    <span v-if="headline" class="charge-readout__value">{{ headline }}</span>
    <font-awesome-icon
      v-else
      :icon="ICONS[charge.state]"
      class="charge-readout__icon"
      aria-hidden="true"
    />
    <span v-if="details || readyAt" class="charge-readout__details">
      <span v-if="details">{{ details }}</span>
      <span
        v-if="readyAt"
        class="charge-readout__ready"
        :title="t('vehicle.chargingNow.readyAt', { time: readyAt })"
      >
        <font-awesome-icon icon="flag-checkered" aria-hidden="true" />
        {{ readyAt }}
      </span>
    </span>
  </button>
</template>
