<script setup lang="ts">
import { computed } from 'vue'
import { useI18n } from 'vue-i18n'
import type { CounterOverDistance, EnergyUnit } from '@/utils/energy'
import { addCounterOverDistance, efficiency, litres } from '@/utils/energy'
import type { MonthTotal } from '@/utils/statistics'
import { approximately, formatDate, formatNumber } from '@/utils/format'
import { useUnits } from '@/composables/useUnits'
// The info button sits on a wrap around the card: the card scrolls sideways, which would clip it.
import CardInfoWrap from './CardInfoWrap.vue'

const props = defineProps<{
  months: MonthTotal[]
  /** What the energy counter holds on this car, or null when that is not known yet. */
  energyUnit: EnergyUnit | null
}>()

const { t } = useI18n()
const units = useUnits()

const distanceHeader = computed(() =>
  t('statistics.months.distance', { unit: units.value.symbol('distance') }),
)
const energyHeader = computed(() =>
  props.energyUnit === 'litres'
    ? t('statistics.months.fuel', { unit: units.value.symbol('volume') })
    : t('statistics.months.energy'),
)

const efficiencyHeader = computed(() =>
  t('statistics.months.efficiency', {
    unit: units.value.symbol(
      props.energyUnit === 'litres' ? 'fuelConsumption' : 'energyPerDistance',
    ),
  }),
)

// What the month used per distance, in the unit the header names, or a dash for a month with too
// little driving to say.
function efficiencyText(used: CounterOverDistance | null): string {
  const perDistance = props.energyUnit ? efficiency(used, props.energyUnit) : null
  return perDistance
    ? (units.value.measure(perDistance.quantity, perDistance.metric)?.value ?? '-')
    : '-'
}

// The counter in what this page shows it in: kWh as it is, a hybrid's hundredths of a litre as
// litres (or gallons). Approximate where it misses some of the driving in the distance beside it.
function energyText(counter: number | null, partial: boolean): string {
  if (counter === null) return '-'
  const fuel = props.energyUnit === 'litres' ? litres(counter) : null
  const shown = fuel !== null ? units.value.convert('volume', fuel) : counter
  return `${approximately(formatNumber(shown, 1, true), partial)}`
}

// The header carries the unit, so a cell is the number alone.
function distanceText(km: number): string {
  return units.value.measure('distance', km, { decimals: 0, grouped: true })?.value ?? '-'
}

const rows = computed(() =>
  props.months.map((m) => ({
    key: m.key,
    month: formatDate(m.start, { month: 'short', year: 'numeric' }),
    trips: m.trips,
    distance: distanceText(m.distanceKm),
    energy: energyText(m.counterTotal, m.counterPartial),
    efficiency: efficiencyText(m.used),
  })),
)

const total = computed(() => {
  const counters = props.months.map((m) => m.counterTotal).filter((c): c is number => c !== null)
  return {
    trips: props.months.reduce((sum, m) => sum + m.trips, 0),
    distance: distanceText(props.months.reduce((sum, m) => sum + m.distanceKm, 0)),
    energy: energyText(
      counters.length ? counters.reduce((sum, c) => sum + c, 0) : null,
      props.months.some((m) => m.counterPartial),
    ),
    efficiency: efficiencyText(
      props.months.reduce<CounterOverDistance | null>(
        (sum, m) => addCounterOverDistance(sum, m.used),
        null,
      ),
    ),
  }
})
</script>

<template>
  <CardInfoWrap
    class="stats-months-wrap"
    :title="t('statistics.months.title')"
    :description="t('statistics.months.description')"
  >
    <section class="stats-months" :aria-label="t('statistics.months.title')">
      <h2 class="stats-months__title">{{ t('statistics.months.title') }}</h2>
      <table class="stats-months__table">
        <thead>
          <tr>
            <th scope="col">{{ t('statistics.months.month') }}</th>
            <th scope="col" class="stats-months__number">{{ t('statistics.months.trips') }}</th>
            <th scope="col" class="stats-months__number">{{ distanceHeader }}</th>
            <th v-if="energyUnit" scope="col" class="stats-months__number">{{ energyHeader }}</th>
            <th v-if="energyUnit" scope="col" class="stats-months__number">
              {{ efficiencyHeader }}
            </th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="row in rows" :key="row.key">
            <th scope="row">{{ row.month }}</th>
            <td class="stats-months__number">{{ row.trips }}</td>
            <td class="stats-months__number">{{ row.distance }}</td>
            <td v-if="energyUnit" class="stats-months__number">{{ row.energy }}</td>
            <td v-if="energyUnit" class="stats-months__number">{{ row.efficiency }}</td>
          </tr>
        </tbody>
        <tfoot>
          <tr>
            <th scope="row">{{ t('statistics.months.total') }}</th>
            <td class="stats-months__number">{{ total.trips }}</td>
            <td class="stats-months__number">{{ total.distance }}</td>
            <td v-if="energyUnit" class="stats-months__number">{{ total.energy }}</td>
            <td v-if="energyUnit" class="stats-months__number">{{ total.efficiency }}</td>
          </tr>
        </tfoot>
      </table>
    </section>
  </CardInfoWrap>
</template>
