<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import DetailModal from './DetailModal.vue'
import ConfirmButton from './ConfirmButton.vue'
import RangeControl from './RangeControl.vue'
import SettingsToggle from './SettingsToggle.vue'
import { useFavouriteRoutesStore } from '@/stores/favouriteRoutes'
import {
  FAVOURITE_ROUTE_NAME_MAX_LENGTH,
  FAVOURITE_ROUTE_RADIUS,
  type FavouriteRoute,
  type FavouriteRouteInput,
} from '@/services/favouriteRoutesApi'
import { useStoreAction } from '@/composables/useStoreAction'
import { useUnits } from '@/composables/useUnits'

// Saves a route from a trip's two ends, or changes one: its name, how near a run has to start and
// stop, and whether the way back counts. The ends come from the trip; to move them, save the route
// again from another trip.
const props = defineProps<{
  open: boolean
  vin: string
  /** What the dialog opens on: a new route's draft, or the route being changed. */
  draft: FavouriteRouteInput | null
  /** The route being changed, or null for a new one. */
  routeId: number | null
}>()

const emit = defineEmits<{
  (e: 'close'): void
  (e: 'saved', route: FavouriteRoute): void
  (e: 'removed', id: number): void
}>()

const { t } = useI18n()
const store = useFavouriteRoutesStore()
const units = useUnits()

const name = ref('')
const radiusMeters = ref<number>(FAVOURITE_ROUTE_RADIUS.default)
const bothWays = ref(true)
const notify = ref(false)
const validationError = ref<string | null>(null)
const { busy, error: actionError, run } = useStoreAction(() => store.actionError)
const formError = computed(() => validationError.value ?? actionError.value)
const isEdit = computed(() => props.routeId !== null)

watch(
  () => props.open,
  (isOpen) => {
    if (!isOpen || !props.draft) return
    name.value = props.draft.name
    radiusMeters.value = props.draft.radiusMeters
    bothWays.value = props.draft.bothWays
    notify.value = props.draft.notify
    validationError.value = null
    actionError.value = null
  },
  { immediate: true },
)

function radiusText(meters: number): string {
  return units.value.format('distance', meters / 1000, { decimals: 2 }) ?? ''
}

function close() {
  if (!busy.value) emit('close')
}

async function submit() {
  const draft = props.draft
  if (!draft) return
  validationError.value = null
  const trimmed = name.value.trim()
  if (!trimmed) {
    validationError.value = t('routes.form.nameRequired')
    return
  }
  let saved: FavouriteRoute | null = null
  const ok = await run(async () => {
    saved = await store.saveRoute(
      props.vin,
      {
        ...draft,
        name: trimmed,
        radiusMeters: radiusMeters.value,
        bothWays: bothWays.value,
        notify: notify.value,
      },
      props.routeId ?? undefined,
    )
  })
  if (ok && saved) emit('saved', saved)
}

async function remove() {
  const id = props.routeId
  if (id === null) return
  const ok = await run(() => store.removeRoute(props.vin, id))
  if (ok) emit('removed', id)
}
</script>

<template>
  <DetailModal
    :open="open"
    :title="isEdit ? t('routes.form.editTitle') : t('routes.form.saveTitle')"
    @close="close"
  >
    <form class="form-stack" @submit.prevent="submit">
      <div class="form-group">
        <label for="favourite-route-name">{{ t('routes.form.name') }}</label>
        <input
          id="favourite-route-name"
          v-model="name"
          type="text"
          class="form-control"
          :maxlength="FAVOURITE_ROUTE_NAME_MAX_LENGTH"
          :placeholder="t('routes.form.namePlaceholder')"
        />
      </div>

      <RangeControl
        v-model="radiusMeters"
        icon="location-dot"
        :label="t('routes.form.radius')"
        :value-text="radiusText(radiusMeters)"
        :min="FAVOURITE_ROUTE_RADIUS.min"
        :max="FAVOURITE_ROUTE_RADIUS.max"
        :step="FAVOURITE_ROUTE_RADIUS.step"
      />
      <p class="text-xs text-muted">{{ t('routes.form.radiusHint') }}</p>

      <SettingsToggle
        v-model="bothWays"
        icon="right-left"
        :label="t('routes.bothWays')"
        :desc="t('routes.form.bothWaysDesc')"
      />

      <SettingsToggle
        v-model="notify"
        icon="bell"
        :label="t('routes.form.notify')"
        :desc="t('routes.form.notifyDesc')"
      />

      <p v-if="formError" class="text-danger text-sm" role="alert">{{ formError }}</p>
    </form>

    <template #footer>
      <ConfirmButton
        v-if="isEdit"
        class="btn-outline-secondary me-auto"
        :disabled="busy"
        icon="trash"
        :label="t('routes.form.remove')"
        :confirm-label="t('routes.form.confirmRemove')"
        :confirm-hint="t('routes.form.removeHint')"
        @confirm="remove"
      />
      <button type="button" class="btn btn-outline-secondary" :disabled="busy" @click="close">
        {{ t('common.cancel') }}
      </button>
      <button type="button" class="btn btn-primary" :disabled="busy" @click="submit">
        {{ t('routes.form.save') }}
      </button>
    </template>
  </DetailModal>
</template>
