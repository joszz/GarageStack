<script setup lang="ts">
import { computed, nextTick, ref, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import type { ChargingNow } from '@/composables/useChargingNow'
import { measureText } from '@/composables/useChargeSession'
import ChargeGauge from './ChargeGauge.vue'

// What the overview adds while the car is plugged in: the charge gauge in the speedometer's corner
// and a line under the battery, both opening the charge's details.
const props = defineProps<{ charge: ChargingNow }>()

const { t } = useI18n()

// The details chart with Chart.js: fetched on the first tap, mounted closed and opened on the next
// tick, as the diagram's other dialogs are.
const open = ref(false)
const ChargingNowModal = shallowRef<typeof import('../ChargingNowModal.vue').default | null>(null)

async function openDetails() {
  ChargingNowModal.value ??= (await import('../ChargingNowModal.vue')).default
  await nextTick()
  open.value = true
}

const label = computed(() => t('vehicle.chargingNow.openDetails', { title: props.charge.title }))

// When it will be done while charging (the gauge has the time left); what it added once done;
// that it waits otherwise.
const line = computed(() => {
  const c = props.charge
  if (c.state === 'idle') return t('vehicle.chargingNow.notCharging')
  if (c.state === 'complete') {
    return c.added ? t('vehicle.chargingNow.addedAmount', { amount: measureText(c.added) }) : null
  }
  return c.readyAt ? t('vehicle.chargingNow.readyAt', { time: c.readyAt }) : null
})
</script>

<template>
  <ChargeGauge :charge="charge" :label="label" @select="openDetails" />
  <button v-if="line" type="button" class="charge-line" :title="label" @click="openDetails">
    {{ line }}
  </button>
  <component
    :is="ChargingNowModal"
    v-if="ChargingNowModal"
    :open="open"
    :charge="charge"
    @close="open = false"
  />
</template>
