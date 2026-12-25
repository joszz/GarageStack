<script setup lang="ts">
import '@/assets/yearReview.css'
import { computed, nextTick, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import ViewHeader from '@/components/ViewHeader.vue'
import StatusCard from '@/components/StatusCard.vue'
import SkeletonCard from '@/components/SkeletonCard.vue'
import StatsChartCard from '@/components/StatsChartCard.vue'
import { useUnits } from '@/composables/useUnits'
import { useChartTheme } from '@/composables/useChartTheme'
import { useYearReview } from '@/composables/useYearReview'
import { heatmapDays, type HeatmapDay } from '@/utils/yearReview'
import { formatDate, formatNumber, numberLocale } from '@/utils/format'
import { formatDurationMs } from '@/utils/tripRows'
import { cityName } from '@/utils/places'
import { reviewCardPng, shareOrSave, type ReviewCard } from '@/utils/yearReviewImage'

// A year of the car at a glance: the totals, a few highlights, the distance month by month, where
// it went most and what it used in each season. The whole page can leave as one picture.

/** How many years back the year picker reaches. */
const YEARS_BACK = 10

const { t } = useI18n()
const units = useUnits()
const chartTheme = useChartTheme()

// In January the year just ended is the one worth looking back on.
const now = new Date()
const year = ref(now.getMonth() === 0 ? now.getFullYear() - 1 : now.getFullYear())
const years = Array.from({ length: YEARS_BACK }, (_, i) => now.getFullYear() - i)

const { review, seasons, loading, error } = useYearReview(year)

const hasTrips = computed(() => review.value.trips > 0)

const distance = computed(() =>
  units.value.measure('distance', review.value.distanceKm, { decimals: 0, grouped: true }),
)
const drivingTime = computed(() => formatDurationMs(review.value.drivingMinutes * 60_000, t))

function monthName(month: number, style: 'long' | 'short' = 'long'): string {
  return formatDate(new Date(year.value, month, 1), { month: style })
}

// 1 January 2023 was a Sunday, so day `n` of that week is weekday `n` as Date counts them.
function weekdayName(weekday: number): string {
  return formatDate(new Date(2023, 0, 1 + weekday), { weekday: 'long' })
}

const longestTrip = computed(() => {
  const trip = review.value.longestTrip
  if (!trip) return null
  const date = formatDate(trip.startedAt, { day: 'numeric', month: 'short' })
  const place = cityName(trip.endPlace)
  return {
    measure: units.value.measure('distance', review.value.longestTripKm, {
      decimals: 0,
      grouped: true,
    }),
    note: place ? t('yearReview.longestTripTo', { date, place }) : date,
  }
})

const highlights = computed(() => {
  const r = review.value
  return [
    {
      key: 'busiest',
      icon: 'calendar-check',
      label: t('yearReview.busiestMonth'),
      value: r.busiestMonth === null ? null : monthName(r.busiestMonth),
      note:
        r.busiestMonth === null
          ? undefined
          : (units.value.format('distance', r.months[r.busiestMonth]!.distanceKm, {
              decimals: 0,
              grouped: true,
            }) ?? undefined),
    },
    {
      key: 'weekday',
      icon: 'calendar-days',
      label: t('yearReview.favouriteDay'),
      value: r.favouriteWeekday === null ? null : weekdayName(r.favouriteWeekday),
      note: undefined,
    },
    {
      key: 'streak',
      icon: 'fire',
      label: t('yearReview.longestStreak'),
      value: t('yearReview.days', r.longestStreakDays),
      note: undefined,
    },
  ]
})

const monthLabels = computed(() => review.value.months.map((m) => monthName(m.month, 'short')))

const chartData = computed(() => ({
  labels: monthLabels.value,
  datasets: [
    {
      type: 'bar' as const,
      label: units.value.symbol('distance'),
      data: review.value.months.map((m) =>
        Math.round(units.value.convert('distance', m.distanceKm)),
      ),
      borderColor: '#0ea5e9',
      backgroundColor: 'rgba(14,165,233,0.7)',
    },
  ],
}))

const chartOptions = computed(() => {
  const { text, grid } = chartTheme.value
  const axis = { grid: { color: grid }, border: { color: grid } }
  return {
    locale: numberLocale(),
    responsive: true,
    // The height comes from yearReview.css, so the chart does not grow with a wide window.
    maintainAspectRatio: false,
    animation: false as const,
    plugins: { legend: { display: false } },
    scales: {
      x: { ...axis, ticks: { color: text, maxRotation: 0, autoSkip: true } },
      y: { ...axis, min: 0, ticks: { color: text } },
    },
  }
})

const heatmap = computed(() => heatmapDays(review.value.year, review.value.dayKm))

// The squares of a whole year do not fit a phone, and the year under way opened on its first months,
// which are empty for a car added later: it opens on today, at the right edge. A year gone by opens
// at its start.
const heatmapScroll = ref<HTMLElement | null>(null)
watch(heatmapScroll, async (box) => {
  if (!box) return
  await nextTick()
  if (year.value !== now.getFullYear()) return
  // A column is a week, and the first one starts with the empty places before 1 January.
  const { lead, days } = heatmap.value
  const weeksSoFar = Math.ceil((lead + days.filter((day) => day.date <= now).length) / 7)
  const weeks = Math.ceil((lead + days.length) / 7)
  box.scrollLeft = Math.max(0, (weeksSoFar / weeks) * box.scrollWidth - box.clientWidth)
})

function dayTitle(day: HeatmapDay): string {
  const date = formatDate(day.date, { weekday: 'short', day: 'numeric', month: 'short' })
  if (day.distanceKm === 0) return date
  return `${date}: ${units.value.format('distance', day.distanceKm, { decimals: 0 })}`
}

const seasonRows = computed(() =>
  seasons.value.map((s) => ({
    season: s.season,
    text: units.value.format(s.efficiency.quantity, s.efficiency.metric) ?? '-',
  })),
)

// The picture: the same numbers and lines as the page, already in the reader's words and units.
const card = computed<ReviewCard>(() => {
  const r = review.value
  const top = r.destinations[0]
  return {
    title: t('yearReview.title'),
    year: String(r.year),
    stats: [
      { value: distance.value?.value ?? '-', label: distance.value?.unit ?? '' },
      { value: formatNumber(r.trips, 0, true), label: t('yearReview.trips') },
      { value: drivingTime.value, label: t('yearReview.drivingTime') },
      { value: formatNumber(r.daysDriven, 0, true), label: t('yearReview.daysDriven') },
    ],
    lines: [
      ...(longestTrip.value
        ? [
            `${t('yearReview.longestTrip')}: ${units.value.format('distance', r.longestTripKm, { decimals: 0, grouped: true })}`,
          ]
        : []),
      ...highlights.value.filter((h) => h.value).map((h) => `${h.label}: ${h.value}`),
      ...(top ? [`${t('yearReview.topDestination')}: ${top.label}`] : []),
    ],
    footer: t('yearReview.cardFooter'),
  }
})

const sharing = ref(false)
const shareError = ref<string | null>(null)

// A canvas cannot read CSS variables, so the theme's colours are looked up when the card is drawn.
function cardColours() {
  const style = getComputedStyle(document.documentElement)
  const token = (name: string, fallback: string) => style.getPropertyValue(name).trim() || fallback
  return {
    background: token('--color-surface', '#ffffff'),
    text: token('--color-text', '#111827'),
    muted: token('--color-text-muted', '#6b7280'),
    accent: token('--color-primary', '#0ea5e9'),
  }
}

async function share() {
  sharing.value = true
  shareError.value = null
  try {
    const png = await reviewCardPng(card.value, cardColours())
    if (!png) {
      shareError.value = t('yearReview.shareFailed')
      return
    }
    await shareOrSave(
      png,
      `garagestack-${review.value.year}.png`,
      `${t('yearReview.title')} ${review.value.year}`,
    )
  } catch {
    shareError.value = t('yearReview.shareFailed')
  } finally {
    sharing.value = false
  }
}
</script>

<template>
  <div class="view-container">
    <ViewHeader
      :title="t('yearReview.title')"
      :caption="String(year)"
      :subtitle="t('yearReview.subtitle')"
    >
      <template #actions>
        <button
          type="button"
          class="btn btn-primary"
          :disabled="!hasTrips || loading || sharing"
          :title="t('yearReview.share')"
          @click="share"
        >
          <font-awesome-icon icon="share-nodes" /><span class="btn__label">{{
            t('yearReview.share')
          }}</span>
        </button>
      </template>
    </ViewHeader>

    <div class="year-review__picker">
      <label for="year-review-year">{{ t('yearReview.year') }}</label>
      <select id="year-review-year" v-model.number="year" class="form-select">
        <option v-for="y in years" :key="y" :value="y">{{ y }}</option>
      </select>
    </div>

    <p v-if="shareError" class="error-state" role="alert">{{ shareError }}</p>

    <div v-if="loading" class="status-grid">
      <SkeletonCard icon="road" />
      <SkeletonCard icon="route" />
      <SkeletonCard icon="clock" />
      <SkeletonCard icon="calendar-days" />
    </div>

    <p v-else-if="error" class="error-state" role="alert">{{ error }}</p>

    <p v-else-if="!hasTrips" class="empty-state">
      <font-awesome-icon icon="route" aria-hidden="true" />
      {{ t('yearReview.empty', { year }) }}
    </p>

    <template v-else>
      <section class="status-grid" :aria-label="t('yearReview.totals')">
        <StatusCard
          icon="road"
          :label="t('yearReview.distance')"
          :value="distance?.value ?? null"
          :unit="distance?.unit"
        />
        <StatusCard
          icon="route"
          :label="t('yearReview.trips')"
          :value="formatNumber(review.trips, 0, true)"
        />
        <StatusCard icon="clock" :label="t('yearReview.drivingTime')" :value="drivingTime" />
        <StatusCard
          icon="calendar-days"
          :label="t('yearReview.daysDriven')"
          :value="formatNumber(review.daysDriven, 0, true)"
        />
      </section>

      <section class="status-grid year-review__section" :aria-label="t('yearReview.highlights')">
        <StatusCard
          icon="star"
          :label="t('yearReview.longestTrip')"
          :value="longestTrip?.measure?.value ?? null"
          :unit="longestTrip?.measure?.unit"
          :note="longestTrip?.note"
        />
        <StatusCard
          v-for="h in highlights"
          :key="h.key"
          :icon="h.icon"
          :label="h.label"
          :value="h.value"
          :note="h.note"
        />
      </section>

      <div class="year-review__section year-review__chart">
        <StatsChartCard
          :title="t('yearReview.perMonth')"
          icon="chart-column"
          type="bar"
          :data="chartData"
          :options="chartOptions"
          :show-info="false"
        />
      </div>

      <section class="year-review__card year-review__section">
        <h2 class="card-title">
          <font-awesome-icon icon="calendar-days" />
          {{ t('yearReview.calendar') }}
        </h2>
        <!-- It scrolls sideways where the year does not fit, so the keyboard can reach it. -->
        <div
          ref="heatmapScroll"
          class="year-review__heatmap-scroll"
          tabindex="0"
          role="group"
          :aria-label="t('yearReview.calendar')"
        >
          <div class="year-review__heatmap" role="img" :aria-label="t('yearReview.calendarLabel')">
            <span
              v-for="n in heatmap.lead"
              :key="`lead-${n}`"
              class="year-review__day year-review__day--lead"
            />
            <span
              v-for="day in heatmap.days"
              :key="day.date.getTime()"
              :class="['year-review__day', `year-review__day--l${day.level}`]"
              :title="dayTitle(day)"
            />
          </div>
        </div>
      </section>

      <div class="year-review__columns year-review__section">
        <section class="year-review__card">
          <h2 class="card-title">
            <font-awesome-icon icon="location-dot" />
            {{ t('yearReview.destinations') }}
          </h2>
          <ol v-if="review.destinations.length" class="year-review__list">
            <li v-for="d in review.destinations" :key="d.label" class="year-review__row">
              <span class="year-review__name">{{ d.label }}</span>
              <span class="text-muted">{{ t('yearReview.visits', d.visits) }}</span>
            </li>
          </ol>
          <p v-else class="text-muted">{{ t('yearReview.noDestinations') }}</p>
        </section>

        <section v-if="seasonRows.length" class="year-review__card">
          <h2 class="card-title">
            <font-awesome-icon icon="temperature-half" />
            {{ t('yearReview.seasons') }}
          </h2>
          <ul class="year-review__list">
            <li v-for="s in seasonRows" :key="s.season" class="year-review__row">
              <span class="year-review__name">{{ t(`yearReview.season.${s.season}`) }}</span>
              <span>{{ s.text }}</span>
            </li>
          </ul>
        </section>
      </div>
    </template>
  </div>
</template>
