<script setup lang="ts">
import '@/assets/brand.css'
import {
  MARK_CENTRING,
  MARK_DOT_RADIUS,
  MARK_DOTS,
  MARK_G_PATHS,
  MARK_INK_VIEW_BOX,
  MARK_S_PATH,
  MARK_STROKE_WIDTH,
  MARK_VIEW_BOX,
} from '@/utils/brandMark'

// The GarageStack logo: the GS mark beside the name, set as the wordmark. Its colours come from
// the --brand-* tokens, so it follows the theme. `tile` puts the mark on the blue app-icon tile.
// Anything in the default slot goes under the name, such as the sign-in card's subtitle.
defineProps<{ tile?: boolean }>()
</script>

<template>
  <span class="brand-logo" :class="{ 'brand-logo--tile': tile }">
    <svg
      class="brand-logo__mark"
      :viewBox="tile ? MARK_VIEW_BOX : MARK_INK_VIEW_BOX"
      aria-hidden="true"
      focusable="false"
    >
      <rect v-if="tile" class="brand-logo__tile" width="64" height="64" rx="14" />
      <g :transform="tile ? MARK_CENTRING : undefined">
        <g fill="none" :stroke-width="MARK_STROKE_WIDTH" stroke-linejoin="round">
          <path v-for="d in MARK_G_PATHS" :key="d" class="brand-logo__g" :d="d" />
          <path class="brand-logo__route" :d="MARK_S_PATH" />
        </g>
        <circle
          v-for="[cx, cy] in MARK_DOTS"
          :key="`${cx},${cy}`"
          class="brand-logo__dot"
          :cx="cx"
          :cy="cy"
          :r="MARK_DOT_RADIUS"
        />
      </g>
    </svg>
    <span class="brand-logo__text">
      <span class="brand-logo__name">Garage<span class="brand-logo__accent">Stack</span></span>
      <slot />
    </span>
  </span>
</template>
