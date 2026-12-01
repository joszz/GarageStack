<script setup lang="ts">
import { onUnmounted, ref, watch } from 'vue'

// A thin line along the bottom of the phone's top bar while the car's data is being fetched, as
// the menu's Refresh turns when the menu is open. It runs most of the way while the fetch is out,
// then fills the bar and fades once the data is in. Decoration only: the data on the page says
// when it is new.

const props = defineProps<{ active: boolean }>()

/** How long the filled line takes to fade (the --done transition in shell.css). */
const REFRESH_BAR_DONE_MS = 500

type Phase = 'idle' | 'running' | 'done'
const phase = ref<Phase>('idle')
let timer: ReturnType<typeof setTimeout> | undefined

watch(
  () => props.active,
  (active) => {
    clearTimeout(timer)
    if (active) {
      phase.value = 'running'
    } else if (phase.value === 'running') {
      phase.value = 'done'
      timer = setTimeout(() => (phase.value = 'idle'), REFRESH_BAR_DONE_MS)
    }
  },
  { immediate: true },
)

onUnmounted(() => clearTimeout(timer))
</script>

<template>
  <div
    class="refresh-bar"
    :class="phase !== 'idle' && `refresh-bar--${phase}`"
    aria-hidden="true"
  />
</template>
