<script setup lang="ts">
import '@/assets/listDetail.css'
import '@/assets/favouriteRoutes.css'
import { computed, onMounted, ref, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useRoute } from 'vue-router'
import { useVehicleStore } from '@/stores/vehicle'
import { useFavouriteRoutesStore } from '@/stores/favouriteRoutes'
import type { FavouriteRoute, FavouriteRouteInput } from '@/services/favouriteRoutesApi'
import { routeInput } from '@/utils/favouriteRoutes'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useReconnect } from '@/composables/useReconnect'
import { useListDetail } from '@/composables/useListDetail'
import { useRoomBelow } from '@/composables/useRoomBelow'
import ViewHeader from '@/components/ViewHeader.vue'
import FavouriteRouteItem from '@/components/FavouriteRouteItem.vue'
import FavouriteRouteDetail from '@/components/FavouriteRouteDetail.vue'
import FavouriteRouteDialog from '@/components/FavouriteRouteDialog.vue'
import DetailModal from '@/components/DetailModal.vue'

const { t } = useI18n()
const route = useRoute()
const vehicleStore = useVehicleStore()
const store = useFavouriteRoutesStore()
const errorMessage = useErrorMessage()

const vin = computed(() => vehicleStore.activeVin)

// ── The route shown in detail ─────────────────────────────

// Beside the list on a desktop, the first until another is picked; in a dialog on a narrower
// screen, once one is picked. A link to /routes/<id> (the dashboard's card) opens on that route.
const {
  wide,
  selected,
  inDialog,
  pick,
  clear: closeDetail,
} = useListDetail(
  (id: number) => store.routes.find((r) => r.id === id),
  () => store.routes[0],
)

useRoomBelow(useTemplateRef<HTMLElement>('detailPanel'))

const detail = computed(() => {
  const shown = selected.value
  if (!shown) return null
  return {
    route: shown,
    runs: store.runs.get(shown.id)?.runs ?? null,
    runsLoading: store.runsLoading,
    runsError: store.runsError,
    scale: vehicleStore.energyCounterScale,
  }
})

function loadRuns(shown: FavouriteRoute | null) {
  if (shown && vin.value && !store.runs.has(shown.id)) void store.fetchRuns(vin.value, shown.id)
}

function retryRuns() {
  if (selected.value && vin.value) void store.fetchRuns(vin.value, selected.value.id)
}

// The one place the runs are asked for: whenever the route shown changes, which loading the list,
// a pick, and a saved change (which forgets the route's runs) each do.
watch(selected, loadRuns)

// ── Loading ───────────────────────────────────────────────

async function load(): Promise<void> {
  await vehicleStore.fetchVehicles()
  if (!vin.value) return
  await store.fetchRoutes(vin.value)
  const linked = Number(route.params.id)
  if (Number.isInteger(linked) && store.routes.some((r) => r.id === linked)) pick(linked)
}

onMounted(load)
// Back from offline: the server's routes replace the ones kept.
useReconnect(load)
// The first load sets the active car itself; only switching to another one loads again.
watch(vin, (now, before) => {
  if (before) {
    closeDetail()
    void load()
  }
})

// ── Changing a route ──────────────────────────────────────

const editing = ref<FavouriteRoute | null>(null)
const editDraft = computed((): FavouriteRouteInput | null =>
  editing.value ? routeInput(editing.value) : null,
)

function edited(saved: FavouriteRoute) {
  editing.value = null
  pick(saved.id)
}

function removed() {
  editing.value = null
  closeDetail()
}
</script>

<template>
  <div class="view-container">
    <ViewHeader :title="t('routes.title')" :subtitle="t('routes.subtitle')" />

    <div v-if="store.loadError" class="empty-state text-danger" role="alert">
      <p>{{ errorMessage(store.loadError) }}</p>
      <button
        type="button"
        class="btn btn-outline-secondary btn-sm"
        :disabled="store.loading"
        @click="load"
      >
        {{ t('common.retry') }}
      </button>
    </div>
    <div v-else-if="!store.loaded" class="empty-state" aria-live="polite">
      {{ t('common.loading') }}
    </div>
    <div v-else-if="store.routes.length === 0" class="empty-state favourite-routes-empty">
      <p>{{ t('routes.empty') }}</p>
      <RouterLink to="/trip-log" class="btn btn-outline-secondary btn-sm">
        <font-awesome-icon icon="book" />{{ t('routes.openTripLog') }}
      </RouterLink>
    </div>
    <div v-else class="list-detail">
      <ul class="list-detail__list">
        <FavouriteRouteItem
          v-for="item in store.routes"
          :key="item.id"
          :route="item"
          :selected="selected?.id === item.id"
          @select="pick(item.id)"
        />
      </ul>

      <aside
        v-if="wide && detail"
        ref="detailPanel"
        class="list-detail__panel"
        :aria-label="t('routes.route')"
      >
        <FavouriteRouteDetail v-bind="detail" @edit="editing = detail.route" @retry="retryRuns" />
      </aside>
    </div>

    <DetailModal :open="inDialog" :title="t('routes.route')" wide @close="closeDetail">
      <FavouriteRouteDetail
        v-if="inDialog && detail"
        v-bind="detail"
        @edit="editing = detail.route"
        @retry="retryRuns"
      />
    </DetailModal>

    <FavouriteRouteDialog
      v-if="vin"
      :open="editing !== null"
      :vin="vin"
      :draft="editDraft"
      :route-id="editing?.id ?? null"
      @close="editing = null"
      @saved="edited"
      @removed="removed"
    />
  </div>
</template>
