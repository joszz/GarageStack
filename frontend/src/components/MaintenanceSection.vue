<script setup lang="ts">
import '@/assets/maintenance.css'
import { onMounted, computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useMaintenanceStore } from '@/stores/maintenance'
import StatusCard from '@/components/StatusCard.vue'
import PlannerSection from '@/components/PlannerSection.vue'
import MaintenanceItemFormModal from '@/components/MaintenanceItemFormModal.vue'
import MaintenanceItemDetailModal from '@/components/MaintenanceItemDetailModal.vue'
import MaintenanceCostCard from '@/components/MaintenanceCostCard.vue'
import type { MaintenanceItem, MaintenanceDueStatus } from '@/services/maintenanceApi'
import { dueStatusVariant, formatIntervalSummary } from '@/utils/maintenance'
import { useUnits } from '@/composables/useUnits'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useReconnect } from '@/composables/useReconnect'

// The planner's maintenance: the car's service items, each due by distance, time or both, and
// what the services cost. A card opens the item's history; the planner's agenda opens it too.

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const store = useMaintenanceStore()
const units = useUnits()
const errorMessage = useErrorMessage()

const vin = computed(() => vehicleStore.activeVin)

const formOpen = ref(false)
const detailOpen = ref(false)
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

const sortedItems = computed(() =>
  [...store.items].sort((a, b) => {
    const order = STATUS_ORDER[a.dueStatus] - STATUS_ORDER[b.dueStatus]
    return order !== 0 ? order : a.name.localeCompare(b.name)
  }),
)

function openAdd() {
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

defineExpose({ openDetail })
</script>

<template>
  <PlannerSection
    :title="t('maintenance.title')"
    icon="screwdriver-wrench"
    :add-label="t('maintenance.addItem')"
    :can-add="!!vin"
    @add="openAdd"
  >
    <div v-if="store.itemsError" class="empty-state text-danger" role="alert">
      {{ errorMessage(store.itemsError) }}
    </div>
    <div v-else-if="!store.loading && sortedItems.length === 0" class="empty-state">
      {{ t('maintenance.empty') }}
    </div>
    <div v-else class="status-card-list">
      <MaintenanceCostCard :costs="store.costs" />
      <StatusCard
        v-for="item in sortedItems"
        :key="item.id"
        icon="screwdriver-wrench"
        :label="item.name"
        :value="t(`maintenance.status.${item.dueStatus}`)"
        :subtitle="formatIntervalSummary(item, t, units)"
        :variant="dueStatusVariant(item.dueStatus)"
        clickable
        @click="openDetail(item)"
      />
    </div>

    <MaintenanceItemFormModal
      v-if="vin"
      :open="formOpen"
      :vin="vin"
      :item="editingItem"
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
