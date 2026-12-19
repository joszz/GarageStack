<script setup lang="ts">
import type { ChargingNow } from '@/composables/useChargingNow'
import { useVehicleStore } from '@/stores/vehicle'
import ChargingNowDetails from './ChargingNowDetails.vue'
import DetailModal from './DetailModal.vue'

// The charge at the cable in full, opened from the overview's charge gauge.
defineProps<{ open: boolean; charge: ChargingNow }>()
defineEmits<{ close: [] }>()

const store = useVehicleStore()
</script>

<template>
  <DetailModal :open="open" :title="charge.title" @close="$emit('close')">
    <ChargingNowDetails :vin="store.activeVin" :charge="charge" />
  </DetailModal>
</template>
