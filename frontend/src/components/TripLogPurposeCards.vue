<script setup lang="ts">
import CardInfoWrap from './CardInfoWrap.vue'
import SkeletonCard from './SkeletonCard.vue'
import StatusCard from './StatusCard.vue'
import { useUnits } from '@/composables/useUnits'
import { PURPOSE_ICONS, type PurposeKey } from '@/utils/tripLog'

/** One purpose's total, as the trip log works it out: its distance, share and colour. */
export interface PurposeCard {
  key: PurposeKey
  title: string
  description: string
  label: string
  value: string | number | null
  variant?: 'info' | 'success' | 'warning'
  share: number
  note: string
  /** Opens something behind the card, such as marking every unclassified trip at once. */
  clickable?: boolean
  /** What clicking the card does, as its tooltip. */
  subtitle?: string
}

// The trip log's distance per purpose, each in its own colour with its share of the distance as a
// bar: in the row of totals on a wider screen, in the dialog behind "With a purpose" on a phone.
// The cards are this component's roots, so they lie in the grid of whatever holds them.
defineProps<{
  cards: readonly PurposeCard[]
  /** True while the trips are on their way: a skeleton stands in for each card's figures. */
  loading?: boolean
}>()
const emit = defineEmits<{ (e: 'open', key: PurposeKey): void }>()

const units = useUnits()
</script>

<template>
  <CardInfoWrap
    v-for="card in cards"
    :key="card.key"
    class="trip-log-purpose-card"
    :title="card.title"
    :description="card.description"
  >
    <SkeletonCard v-if="loading" :icon="PURPOSE_ICONS[card.key]" note bar />
    <StatusCard
      v-else
      :icon="PURPOSE_ICONS[card.key]"
      :label="card.label"
      :value="card.value"
      :unit="units.symbol('distance')"
      :variant="card.variant"
      :note="card.note"
      :share="card.share"
      :share-label="card.note"
      :subtitle="card.subtitle"
      :clickable="card.clickable"
      @click="emit('open', card.key)"
    />
  </CardInfoWrap>
</template>
