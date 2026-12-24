<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useMaintenanceStore } from '@/stores/maintenance'
import { useVehicleStore } from '@/stores/vehicle'
import { maintenanceSuggestions } from '@/utils/maintenanceSuggestions'

// Common services the car does not keep an item for yet, each a tap away: in the form for a new
// item, and in the planner's panel while there is little in it.
const emit = defineEmits<{ pick: [name: string] }>()

const { t } = useI18n()
const store = useMaintenanceStore()
const vehicleStore = useVehicleStore()

const names = computed(() =>
  maintenanceSuggestions(
    vehicleStore.effectiveVehicleType,
    store.items.map((item) => item.name),
    t,
  ),
)
</script>

<template>
  <div v-if="names.length > 0" class="maintenance-suggestions">
    <p class="text-muted text-xs">{{ t('maintenance.suggestions.hint') }}</p>
    <div class="toggle-chip-group" role="group" :aria-label="t('maintenance.suggestions.title')">
      <button
        v-for="name in names"
        :key="name"
        type="button"
        class="toggle-chip"
        @click="emit('pick', name)"
      >
        <font-awesome-icon icon="plus" aria-hidden="true" />{{ name }}
      </button>
    </div>
  </div>
</template>
