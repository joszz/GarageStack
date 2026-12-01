<script setup lang="ts">
import { useId } from 'vue'
import { useI18n } from 'vue-i18n'

/**
 * The legend laid over the map, in the map's tool column under the zoom control (map.css's
 * .map-tools). It folds away to a single button the size of a zoom button, so on a phone's short
 * map it covers nothing until it is asked for. Every key the map shows goes in as a
 * MapLegendSection, so there is only ever one button however many keys apply.
 *
 * @model expanded Whether the legend is open. Owned by the parent so it outlives the legend itself:
 *   the legend unmounts and comes back each time another trip is selected, and should come back
 *   as the user left it.
 */
const expanded = defineModel<boolean>('expanded', { required: true })

const { t } = useI18n()
const panelId = useId()
</script>

<template>
  <div class="map-legend">
    <button
      type="button"
      class="map-control-btn map-legend__toggle"
      :aria-expanded="expanded"
      :aria-controls="panelId"
      :aria-label="t('trips.legend')"
      :title="t('trips.legend')"
      @click="expanded = !expanded"
    >
      <font-awesome-icon :icon="expanded ? 'xmark' : 'circle-info'" />
    </button>
    <div
      v-show="expanded"
      :id="panelId"
      class="map-legend__panel"
      role="group"
      :aria-label="t('trips.legend')"
    >
      <slot />
    </div>
  </div>
</template>
