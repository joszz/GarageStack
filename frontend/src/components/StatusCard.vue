<script setup lang="ts">
import { computed } from 'vue'

type Variant = 'success' | 'warning' | 'danger' | 'info'

const props = defineProps<{
  icon: string
  label: string
  value: string | number | null
  unit?: string
  subtitle?: string
  /** A short line under the value, shown on the card itself (subtitle is only a tooltip). */
  note?: string
  /** A part of a whole, from 0 to 1, drawn as a thin bar under the value. */
  share?: number
  /**
   * A whole split into parts, drawn as one bar under the value, each part in its variant's colour
   * (the accent without one). The shares add up to 1 at most; what is left stays the bar's track.
   */
  segments?: readonly { share: number; variant?: Variant }[]
  /** Names the bar (share or segments) for screen readers; the note usually says the same. */
  shareLabel?: string
  variant?: Variant
  clickable?: boolean
}>()

const emit = defineEmits<{ (e: 'click'): void }>()

function emitClickIfClickable(clickable?: boolean) {
  if (clickable) emit('click')
}

// Each part starts where the one before it ends, on a bar 100 units wide. An SVG's x and width are
// attributes, not styles, so the bar needs no inline style the Content Security Policy refuses.
const segmentRects = computed(() => {
  let x = 0
  return (props.segments ?? []).map((part) => {
    const width = Math.max(0, part.share) * 100
    const rect = { x, width, variant: part.variant }
    x += width
    return rect
  })
})

function valueTitle(): string {
  if (props.value === null) return '-'
  return props.unit ? `${props.value} ${props.unit}` : String(props.value)
}
</script>

<template>
  <div
    class="status-card"
    :class="[variant ? `status-card--${variant}` : '', clickable ? 'status-card--clickable' : '']"
    :title="subtitle"
    :role="clickable ? 'button' : undefined"
    :tabindex="clickable ? 0 : undefined"
    @click="emitClickIfClickable(clickable)"
    @keydown.enter="emitClickIfClickable(clickable)"
    @keydown.space.prevent="emitClickIfClickable(clickable)"
  >
    <div class="status-card__icon" aria-hidden="true">
      <font-awesome-icon :icon="icon" />
    </div>
    <div class="status-card__body">
      <span class="status-card__label" :title="label">{{ label }}</span>
      <span class="status-card__value" :title="valueTitle()">
        {{ value ?? '-'
        }}<span v-if="unit && value !== null" class="status-card__unit"> {{ unit }}</span>
      </span>
      <span v-if="note" class="status-card__note" :title="note">{{ note }}</span>
      <svg
        v-if="segments"
        class="status-card__segments"
        viewBox="0 0 100 4"
        preserveAspectRatio="none"
        role="img"
        :aria-label="shareLabel"
      >
        <rect
          v-for="(part, index) in segmentRects"
          :key="index"
          class="status-card__segment"
          :class="part.variant ? `status-card__segment--${part.variant}` : ''"
          :x="part.x"
          y="0"
          :width="part.width"
          height="4"
        />
      </svg>
      <progress
        v-else-if="share !== undefined"
        class="share-bar"
        :class="variant ? `share-bar--${variant}` : ''"
        max="1"
        :value="share"
        :aria-label="shareLabel"
      />
    </div>
    <font-awesome-icon
      v-if="clickable"
      icon="chevron-right"
      class="status-card__chevron"
      aria-hidden="true"
    />
  </div>
</template>
