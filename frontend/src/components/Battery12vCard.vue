<script setup lang="ts">
import { computed, nextTick, ref, shallowRef } from 'vue'
import { useI18n } from 'vue-i18n'
import StatusCard from './StatusCard.vue'
import { useAuxBatteryWarning } from '@/composables/useAuxBatteryWarning'
import { formatNumber } from '@/utils/format'

// The 12 V battery's voltage now, red below the level the low-12V notification warns below. It
// opens the last month of where the battery rested (Battery12vHistoryModal).
const props = defineProps<{ voltage: number | null }>()

const { t } = useI18n()
const warning = useAuxBatteryWarning()

const variant = computed(() => {
  if (props.voltage === null) return undefined
  const level = warning.volts.value
  return level !== null && props.voltage < level ? 'danger' : 'success'
})

// Fetched on the first tap rather than with the dashboard, and mounted closed then opened on the
// next tick: a dialog mounted already open would skip its fade-in and the fetch its watcher starts.
const HistoryModal = shallowRef<typeof import('./Battery12vHistoryModal.vue').default | null>(null)
const historyOpen = ref(false)

async function openHistory() {
  HistoryModal.value ??= (await import('./Battery12vHistoryModal.vue')).default
  await nextTick()
  historyOpen.value = true
}
</script>

<template>
  <StatusCard
    icon="battery-three-quarters"
    :label="t('vehicle.battery')"
    :value="voltage !== null ? formatNumber(voltage) : null"
    unit="V"
    :variant="variant"
    clickable
    @click="openHistory"
  />
  <component
    :is="HistoryModal"
    v-if="HistoryModal"
    :open="historyOpen"
    @close="historyOpen = false"
  />
</template>
