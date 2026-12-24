<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import PlannerSection from '@/components/PlannerSection.vue'
import { useConnection } from '@/composables/useConnection'
import { useUnits } from '@/composables/useUnits'
import type { ClimateSchedule } from '@/services/climateScheduleApi'
import { weatherApi, type WeatherDay } from '@/services/weatherApi'
import { entryIcon, entryTitle, type AgendaEntry } from '@/utils/agenda'
import { formatDate, formatNumber, formatTime } from '@/utils/format'
import { buildWeek, type WeekEvent } from '@/utils/week'

// The planner's next seven days, side by side: the climate runs and what comes due on each, over
// the forecast where the deployment fetches one. With neither there is nothing to show, and the
// strip stays away. The forecast is an extra: when it cannot be had, the days do without.

const props = defineProps<{
  vin: string | null
  entries: readonly AgendaEntry[]
  schedules: readonly ClimateSchedule[]
}>()

const emit = defineEmits<{ select: [entry: AgendaEntry] }>()

/** A chance of rain below this is not worth a mention. */
const RAIN_LIKELY_PERCENT = 40

const { t } = useI18n()
const units = useUnits()
const connection = useConnection()

const forecast = ref<readonly WeatherDay[]>([])

watch(
  () => props.vin,
  async (vin) => {
    forecast.value = []
    if (!vin) return
    const days = await weatherApi.week(vin).catch(() => [])
    // The answer for a car switched away from says nothing about this one.
    if (props.vin === vin) forecast.value = days
  },
  { immediate: true },
)

function temperature(celsius: number): string {
  return units.value.format('temperature', celsius, { decimals: 0 })!
}

// As short as it gets, two to a day. The unit is in the text a screen reader hears.
function degrees(celsius: number): string {
  return `${units.value.measure('temperature', celsius, { decimals: 0 })!.value}°`
}

function weather(date: string) {
  const day = forecast.value.find((d) => d.date === date)
  if (!day) return null
  const chance = day.precipitationProbability ?? 0
  return {
    max: degrees(day.maxTemperatureC),
    min: degrees(day.minTemperatureC),
    maxLabel: t('planner.warmest', { temperature: temperature(day.maxTemperatureC) }),
    minLabel: t('planner.coldest', { temperature: temperature(day.minTemperatureC) }),
    freezes: day.minTemperatureC <= 0,
    rain: chance >= RAIN_LIKELY_PERCENT ? formatNumber(chance, 0) : null,
  }
}

const days = computed(() =>
  buildWeek(props.entries, props.schedules).map((day, index) => ({
    ...day,
    today: index === 0,
    weekday: formatDate(day.at, { weekday: 'short' }),
    label: formatDate(day.at, { weekday: 'long', day: 'numeric', month: 'long' }),
    weather: weather(day.date),
  })),
)

const shown = computed(
  () => forecast.value.length > 0 || days.value.some((day) => day.events.length > 0),
)

// The time of a run; for the rest the day is all there is, and the name says what it is.
function eventText(event: WeekEvent): string {
  return event.kind === 'climate' ? formatTime(event.at) : entryTitle(event, t)
}

function eventLabel(event: WeekEvent): string {
  const title = entryTitle(event, t)
  return event.kind === 'climate' ? `${title}, ${formatTime(event.at)}` : title
}

// Changing a schedule or a reminder needs the server, as in the agenda.
function closed(event: WeekEvent): boolean {
  return (event.kind === 'climate' || event.kind === 'reminder') && !connection.reachable
}
</script>

<template>
  <PlannerSection
    v-if="shown"
    class="planner-week"
    :title="t('planner.week')"
    icon="calendar-days"
    :summary="forecast.length > 0 ? t('planner.forecastSource') : undefined"
  >
    <ol class="planner-week__days">
      <li
        v-for="day in days"
        :key="day.date"
        class="planner-week__day"
        :class="{ 'planner-week__day--today': day.today }"
      >
        <p class="planner-week__date">
          <span class="visually-hidden">{{ day.label }}</span>
          <span class="planner-week__weekday" aria-hidden="true">{{ day.weekday }}</span>
          <span class="planner-week__number" aria-hidden="true">{{ day.at.getDate() }}</span>
        </p>
        <p v-if="day.weather" class="planner-week__weather">
          <span role="img" :aria-label="day.weather.maxLabel" :title="day.weather.maxLabel">{{
            day.weather.max
          }}</span>
          <span
            class="planner-week__min"
            role="img"
            :aria-label="day.weather.minLabel"
            :title="day.weather.minLabel"
            >{{ day.weather.min }}</span
          >
          <span
            v-if="day.weather.freezes"
            class="planner-week__sign"
            role="img"
            :aria-label="t('planner.frost')"
            :title="t('planner.frost')"
            ><font-awesome-icon icon="snowflake"
          /></span>
          <span
            v-if="day.weather.rain"
            class="planner-week__sign"
            role="img"
            :aria-label="t('planner.rainChance', { percent: day.weather.rain })"
            :title="t('planner.rainChance', { percent: day.weather.rain })"
            ><font-awesome-icon icon="cloud-rain"
          /></span>
        </p>
        <button
          v-for="event in day.events"
          :key="event.key"
          type="button"
          class="planner-week__event"
          :class="`planner-week__event--${event.kind}`"
          :disabled="closed(event)"
          :aria-label="eventLabel(event)"
          :title="eventLabel(event)"
          @click="emit('select', event)"
        >
          <font-awesome-icon :icon="entryIcon(event)" aria-hidden="true" />
          <span class="planner-week__event-text">{{ eventText(event) }}</span>
        </button>
      </li>
    </ol>
  </PlannerSection>
</template>
