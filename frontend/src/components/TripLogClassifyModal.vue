<script setup lang="ts">
import { useI18n } from 'vue-i18n'
import { TRIP_PURPOSES, type TripPurpose } from '@/services/tripLogApi'
import { PURPOSE_ICONS } from '@/utils/tripLog'
import DetailModal from './DetailModal.vue'

defineProps<{
  open: boolean
  /** How many visible trips have no purpose yet. */
  trips: number
  /** How far they went, already formatted in the user's units. */
  distance: string
  /** A purpose is being saved: the buttons wait, and the dialog stays open. */
  busy: boolean
}>()

const emit = defineEmits<{
  (e: 'classify', purpose: TripPurpose): void
  (e: 'close'): void
}>()

const { t } = useI18n()
</script>

<template>
  <DetailModal :open="open" :title="t('tripLog.classifyTitle')" @close="emit('close')">
    <p class="text-sm">{{ t('tripLog.classifyAll', { n: trips, distance }, trips) }}</p>
    <div class="trip-log-classify">
      <button
        v-for="purpose in TRIP_PURPOSES"
        :key="purpose"
        type="button"
        class="btn btn-outline-secondary"
        :disabled="busy"
        @click="emit('classify', purpose)"
      >
        <font-awesome-icon :icon="PURPOSE_ICONS[purpose]" />{{ t(`tripLog.purpose.${purpose}`) }}
      </button>
    </div>
  </DetailModal>
</template>
