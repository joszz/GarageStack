<script setup lang="ts">
import '@/assets/maintenance.css'
import { onMounted, computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useMaintenanceStore } from '@/stores/maintenance'
import PlannerSection from '@/components/PlannerSection.vue'
import MaintenanceItemFormModal from '@/components/MaintenanceItemFormModal.vue'
import MaintenanceItemDetailModal from '@/components/MaintenanceItemDetailModal.vue'
import MaintenanceItemRow from '@/components/MaintenanceItemRow.vue'
import MaintenanceCosts from '@/components/MaintenanceCosts.vue'
import MaintenanceSuggestions from '@/components/MaintenanceSuggestions.vue'
import type { MaintenanceItem, MaintenanceDueStatus } from '@/services/maintenanceApi'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useReconnect } from '@/composables/useReconnect'
import { useConnection } from '@/composables/useConnection'

// The planner's maintenance: the car's service items, each due by distance, time or both, and
// what the services cost. A row opens the item's history; the planner's agenda opens it too, and
// its header's add button opens the form.

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const store = useMaintenanceStore()
const errorMessage = useErrorMessage()
// Adding an item needs the server.
const connection = useConnection()

const vin = computed(() => vehicleStore.activeVin)

const formOpen = ref(false)
const detailOpen = ref(false)
// A car with fewer items than this gets suggestions in the panel; the form always has them.
const FEW_ITEMS = 3

const suggestedName = ref<string>()
const editingItem = ref<MaintenanceItem | null>(null)
const selectedItem = ref<MaintenanceItem | null>(null)

async function load() {
  await vehicleStore.fetchVehicles()
  if (vin.value) await Promise.all([store.fetchItems(vin.value), store.fetchCosts(vin.value)])
}

onMounted(load)
// Back from offline: the server's items replace the saved ones.
useReconnect(load)

const STATUS_ORDER: Record<MaintenanceDueStatus, number> = {
  overdue: 0,
  dueSoon: 1,
  ok: 2,
  unknown: 3,
}

const suggests = computed(
  () =>
    vin.value !== null &&
    connection.reachable &&
    !store.loading &&
    !store.itemsError &&
    store.items.length < FEW_ITEMS,
)

const sortedItems = computed(() =>
  [...store.items].sort((a, b) => {
    const order = STATUS_ORDER[a.dueStatus] - STATUS_ORDER[b.dueStatus]
    return order !== 0 ? order : a.name.localeCompare(b.name)
  }),
)

function openAdd(name?: string) {
  suggestedName.value = name
  editingItem.value = null
  formOpen.value = true
}

function openDetail(item: MaintenanceItem) {
  selectedItem.value = item
  detailOpen.value = true
}

function openEditFromDetail(item: MaintenanceItem) {
  detailOpen.value = false
  editingItem.value = item
  formOpen.value = true
}

watch(vin, (v) => {
  if (!v) return
  store.fetchItems(v)
  store.fetchCosts(v)
})

defineExpose({ openAdd, openDetail })
</script>

<template>
  <PlannerSection :title="t('maintenance.title')" icon="screwdriver-wrench">
    <div v-if="store.itemsError" class="empty-state text-danger" role="alert">
      {{ errorMessage(store.itemsError) }}
    </div>
    <div v-else-if="!store.loading && sortedItems.length === 0" class="empty-state">
      {{ t('maintenance.empty') }}
    </div>
    <ul v-else class="planner-list">
      <MaintenanceItemRow
        v-for="item in sortedItems"
        :key="item.id"
        :item="item"
        @open="openDetail(item)"
      />
    </ul>
    <MaintenanceSuggestions v-if="suggests" @pick="openAdd" />
    <MaintenanceCosts v-if="!store.itemsError" :costs="store.costs" />

    <MaintenanceItemFormModal
      v-if="vin"
      :open="formOpen"
      :vin="vin"
      :item="editingItem"
      :suggested-name="suggestedName"
      @close="formOpen = false"
    />
    <MaintenanceItemDetailModal
      v-if="vin"
      :open="detailOpen"
      :vin="vin"
      :item="selectedItem"
      @close="detailOpen = false"
      @edit="openEditFromDetail"
    />
  </PlannerSection>
</template>
