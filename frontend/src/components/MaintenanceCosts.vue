<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import type { MaintenanceCost } from '@/services/maintenanceApi'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { formatCurrency } from '@/utils/currency'
import { costTotals } from '@/utils/maintenance'

// What the services cost, under the maintenance items.
const props = defineProps<{
  /** Every service of the car that has a cost. */
  costs: readonly MaintenanceCost[]
}>()

const { t } = useI18n()
const settings = useUiSettingsStore()

const figures = computed(() => {
  const totals = costTotals(props.costs)
  if (!totals) return null
  return (['thisYear', 'lastYear', 'allTime'] as const).map((period) => ({
    period,
    amount: formatCurrency(totals[period], settings.effectiveCurrency),
  }))
})
</script>

<template>
  <!-- Only once a service has a cost: a history without any shows no row of zeroes. -->
  <dl v-if="figures" class="maintenance-costs" :title="t('maintenance.costs.hint')">
    <div v-for="{ period, amount } in figures" :key="period" class="maintenance-costs__figure">
      <dt>{{ t(`maintenance.costs.${period}`) }}</dt>
      <dd>{{ amount }}</dd>
    </div>
  </dl>
</template>
