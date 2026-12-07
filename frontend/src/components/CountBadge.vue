<script setup lang="ts">
import { computed } from 'vue'

/**
 * The number on a button that says how many of something there are: unread notifications on the
 * bell, settings in use on a filter button. One size wherever it shows (see buttons.css); nothing
 * at zero. A glyph only: the button's own name carries the count for a screen reader.
 *
 * @param alert For something waiting to be read, in the alert colour rather than the accent.
 * @param corner Over the button's top right corner rather than in its row, so a count appearing
 *   never changes the button's width.
 */
const props = defineProps<{ count: number; alert?: boolean; corner?: boolean }>()

/** Past two digits the badge would outgrow the button it sits on. */
const MAX_SHOWN = 99

const shown = computed(() => (props.count > MAX_SHOWN ? `${MAX_SHOWN}+` : String(props.count)))
</script>

<template>
  <span
    v-if="count > 0"
    class="count-badge"
    :class="{ 'count-badge--alert': alert, 'count-badge--corner': corner }"
    aria-hidden="true"
    ><span class="count-badge__number">{{ shown }}</span></span
  >
</template>
