<script setup lang="ts">
import { computed, ref } from 'vue'
import { useI18n } from 'vue-i18n'
import DataDetailsModal from './DataDetailsModal.vue'
import { useConnection } from '@/composables/useConnection'
import { useDataFreshness } from '@/composables/useDataFreshness'
import { useRefresh } from '@/composables/useRefresh'

// Says so on the page itself once the car's last report is a day old: the menu's info button
// turns amber then too, but a battery level from three days ago looks no different from one from
// a minute ago on the cards. Opens the same data details the info button does. Left to the
// offline notice while the server cannot be reached, as that already says what the page shows.

const { t } = useI18n()
const connection = useConnection()
const { reportedAt, freshness, describeTime } = useDataFreshness()
const { canRefresh, refreshing, disabled: refreshDisabled, refresh } = useRefresh()

const shown = computed(
  () => connection.reachable && reportedAt.value !== null && freshness.value !== 'fresh',
)
const message = computed(() => t('carStatus.staleNotice', { time: describeTime(reportedAt.value) }))
const detailsOpen = ref(false)
</script>

<template>
  <div v-if="shown" class="page-notice" role="status">
    <font-awesome-icon icon="triangle-exclamation" aria-hidden="true" />
    <span class="page-notice__text">{{ message }}</span>
    <button
      type="button"
      class="btn btn-outline-secondary btn-sm page-notice__action"
      @click="detailsOpen = true"
    >
      {{ t('carStatus.dataDetails') }}
    </button>
  </div>
  <DataDetailsModal
    :open="detailsOpen"
    :can-refresh="canRefresh"
    :refreshing="refreshing"
    :refresh-disabled="refreshDisabled"
    @close="detailsOpen = false"
    @refresh="refresh"
  />
</template>
