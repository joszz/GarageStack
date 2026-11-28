<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import { useVehicleStore } from '@/stores/vehicle'
import { useRefresh } from '@/composables/useRefresh'
import { useNow } from '@/composables/useNow'
import { formatDateTime, formatTime } from '@/utils/format'
import {
  AGING_AFTER_HOURS,
  STALE_AFTER_HOURS,
  dataFreshness,
  lastReportAt,
} from '@/utils/dataFreshness'

// The menu's line on how fresh the data is: when this app last fetched it, the prominent line,
// and below it when the car last reported, which colours the whole as it ages. While the server
// can be reached it is the button that asks the car for fresh data.

const { t } = useI18n()
const vehicleStore = useVehicleStore()
const { canRefresh, refreshing, disabled, refresh } = useRefresh()
// A page left open ages without any new data to recompute it.
const now = useNow()

const fetchedText = computed(() => {
  const at = vehicleStore.lastUpdated
  return at ? `${t('common.fetched')} ${formatTime(at)}` : null
})

const reportedAt = computed(() => {
  const status = vehicleStore.currentStatus
  return status ? lastReportAt(status) : null
})

const recordedText = computed(() => {
  const at = reportedAt.value
  if (!at) return null
  const time = formatDateTime(at, {
    month: 'short',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  })
  return `${t('common.recorded')} ${time}`
})

const freshness = computed(() =>
  reportedAt.value ? dataFreshness(reportedAt.value, now.value) : 'fresh',
)

const staleHint = computed(() => {
  if (freshness.value === 'fresh') return null
  const hours = freshness.value === 'stale' ? STALE_AFTER_HOURS : AGING_AFTER_HOURS
  return t('common.noReportFor', { hours })
})

const details = computed(() => [fetchedText.value, recordedText.value].filter(Boolean).join(', '))

const buttonAttrs = computed(() => ({
  type: 'button',
  disabled: disabled.value,
  'aria-label': t('control.refreshDetails', { details: details.value }),
  onClick: refresh,
}))
</script>

<template>
  <component
    :is="canRefresh ? 'button' : 'div'"
    v-if="fetchedText || recordedText"
    class="sidebar-refresh"
    :class="[
      canRefresh ? 'sidebar-action sidebar-refresh-btn' : 'sidebar-timestamp',
      `sidebar-refresh--${freshness}`,
    ]"
    :title="staleHint ?? (canRefresh ? t('control.refresh') : undefined)"
    v-bind="canRefresh ? buttonAttrs : {}"
  >
    <font-awesome-icon
      :icon="refreshing || freshness === 'fresh' ? 'rotate' : 'triangle-exclamation'"
      class="sidebar-refresh__icon"
      :spin="refreshing"
      aria-hidden="true"
    />
    <span class="sidebar-refresh__lines">
      <span v-if="fetchedText" class="sidebar-refresh__fetched">{{ fetchedText }}</span>
      <span v-if="recordedText" class="sidebar-refresh__recorded">{{ recordedText }}</span>
    </span>
  </component>
</template>
