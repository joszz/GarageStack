<script setup lang="ts">
import { computed, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useRdwStore } from '@/stores/rdw'
import { useRegistration } from '@/composables/useRegistration'
import ExpandableStatusCard from './ExpandableStatusCard.vue'
import RdwDetails from './RdwDetails.vue'

// The Dutch registration: when the APK runs out, the open recalls and the insurance, as the RDW
// has them. The card shows the APK; the dialog shows everything, each open recall in full.
const { t } = useI18n()
const vehicleStore = useVehicleStore()
const store = useRdwStore()
const { value, note, variant } = useRegistration()

const vin = computed(() => vehicleStore.activeVin)

watch(
  vin,
  (v) => {
    if (v) store.ensureLoaded(v)
  },
  { immediate: true },
)
</script>

<template>
  <ExpandableStatusCard
    icon="clipboard-check"
    :title="t('rdw.title')"
    :value="value"
    :note="note"
    :variant="variant"
  >
    <RdwDetails />
  </ExpandableStatusCard>
</template>
