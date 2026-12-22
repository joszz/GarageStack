<script setup lang="ts">
import { computed, nextTick, ref, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import type { ChargingNow } from '@/composables/useChargingNow'
import ChargeReadout from './ChargeReadout.vue'
import ChargeRing from './ChargeRing.vue'

// What the overview adds while the car is plugged in: the ring around it, and the charge in words
// above it, which opens the charge's details.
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
</script>

<template>
  <ChargeRing :progress="charge.progress" :charging="charge.state === 'charging'" />
  <ChargeReadout :charge="charge" :label="label" @select="openDetails" />
  <component
    :is="ChargingNowModal"
    v-if="ChargingNowModal"
    :open="open"
    :charge="charge"
    @close="open = false"
  />
</template>
