<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import type { FavouriteRoute } from '@/services/favouriteRoutesApi'
import SettingsToggle from './SettingsToggle.vue'

// One favourite route to narrow a list or the map to its runs, or every trip. The trip log and the
// map each keep their own choice; this is the row both filter panels show for it. Left out while
// the car has no routes, unless one is chosen, so the choice can still be cleared.
const routeId = defineModel<number | null>({ required: true })

const props = defineProps<{
  routes: readonly Pick<FavouriteRoute, 'id' | 'name'>[]
  desc: string
}>()

const { t } = useI18n()

// A saved choice for a route the car does not have (another car's, or one removed) reads as none.
const known = computed(() => props.routes.some((route) => route.id === routeId.value))
const value = computed({
  get: () => (known.value ? String(routeId.value) : ''),
  set: (picked: string) => {
    routeId.value = picked === '' ? null : Number(picked)
  },
})
</script>

<template>
  <SettingsToggle
    v-if="routes.length > 0 || routeId !== null"
    class="settings-toggle--stacked"
    :label="t('routes.filter.label')"
    :desc="desc"
    icon="route"
  >
    <template #control>
      <select v-model="value" class="form-select" :aria-label="t('routes.filter.label')">
        <option value="">{{ t('routes.filter.all') }}</option>
        <option v-for="route in routes" :key="route.id" :value="String(route.id)">
          {{ route.name }}
        </option>
      </select>
    </template>
  </SettingsToggle>
</template>
