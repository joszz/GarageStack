<script setup lang="ts">
import '@/assets/fireworks.css'
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { useNewYear } from '@/composables/useNewYear'
import { useFireworksStore } from '@/stores/fireworks'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { FireworksPlayer } from '@/themes/fireworks/player'
import { ambient, countdown, midnight, onRequest, OPENING } from '@/themes/fireworks/shows'
import { readToken } from '@/utils/theme'
import NightSky from './NightSky.vue'

// The fireworks of a theme: behind the page now and then, and in front of it, without taking a
// tap, when someone asks for them, in the last ten seconds of the year and as the new one starts.

const COLOR_TOKENS = [
  '--color-primary-light',
  '--series-2',
  '--series-3',
  '--series-4',
  '--series-5',
  '--series-6',
]
const PAUSE_SECONDS = { shortest: 9, longest: 22 }
/** The words go after a few seconds; the fireworks go on. */
const GREETING_MS = 7000
/** Below this the countdown is spelled in the sky. */
const COUNTDOWN_FROM = 10

const { t } = useI18n()
const settings = useUiSettingsStore()
const fireworks = useFireworksStore()
const newYear = useNewYear()

const canvas = ref<HTMLCanvasElement>()
const inFront = ref(false)
const greeting = ref(false)
const visible = ref(!document.hidden)
let player: FireworksPlayer | null = null
let nextAmbient: ReturnType<typeof setTimeout> | undefined
let endOfGreeting: ReturnType<typeof setTimeout> | undefined
let greeted = false

const colors = () => COLOR_TOKENS.map((token) => readToken(token, '#ffffff'))
const isDark = () => settings.effectiveTheme === 'dark'

/** Something behind the page after a while, unless it stands still or nobody looks. */
function waitForAmbient() {
  clearTimeout(nextAmbient)
  if (!settings.themeMoves || !visible.value) return
  const { shortest, longest } = PAUSE_SECONDS
  nextAmbient = setTimeout(
    () => player?.play(ambient()),
    (shortest + Math.random() * (longest - shortest)) * 1000,
  )
}

function onIdle() {
  inFront.value = false
  waitForAmbient()
}

function playInFront(cues: Parameters<FireworksPlayer['play']>[0]) {
  clearTimeout(nextAmbient)
  inFront.value = true
  player?.play(cues)
}

onMounted(() => {
  player = new FireworksPlayer(canvas.value!, colors(), isDark(), onIdle)
  if (!greet() && settings.themeMoves && visible.value) player.play(OPENING)
  window.addEventListener('resize', onResize)
  document.addEventListener('visibilitychange', onVisibilityChange)
})

onBeforeUnmount(() => {
  window.removeEventListener('resize', onResize)
  document.removeEventListener('visibilitychange', onVisibilityChange)
  player?.stop()
  clearTimeout(nextAmbient)
  clearTimeout(endOfGreeting)
})

const onResize = () => player?.resize()

function onVisibilityChange() {
  visible.value = !document.hidden
  if (visible.value) waitForAmbient()
  else player?.stop()
}

// Another theme with the same effect: its colours, from the next burst on.
watch(
  () => settings.colorTheme,
  () => player?.recolor(colors(), isDark()),
  { flush: 'post' },
)
watch(
  () => settings.themeMoves,
  (moves) => (moves ? player?.play(OPENING) : player?.stop()),
)

// Asked for, so it goes off even where the sky stands still.
watch(
  () => fireworks.requests,
  () => playInFront(onRequest(newYear.value.phase === 'none' ? null : newYear.value.year)),
)

const secondsLeft = computed(() =>
  newYear.value.phase === 'countdown' && newYear.value.seconds <= COUNTDOWN_FROM
    ? newYear.value.seconds
    : null,
)
watch(secondsLeft, (seconds) => {
  if (seconds !== null && settings.themeMoves && visible.value) playInFront(countdown(seconds))
})

// The turn of the year, or the first look at the page within an hour of it.
const isFresh = computed(() => newYear.value.phase === 'happy' && newYear.value.fresh)
watch([isFresh, visible, () => settings.themeMoves], greet)

/** Says whether it did: once per visit, and only to someone who is looking. */
function greet(): boolean {
  const at = newYear.value
  if (greeted || at.phase !== 'happy' || !at.fresh || !visible.value || !settings.themeMoves)
    return false
  greeted = true
  greeting.value = true
  endOfGreeting = setTimeout(() => (greeting.value = false), GREETING_MS)
  playInFront(midnight(at.year))
  return true
}
</script>

<template>
  <NightSky :twinkling="settings.themeMoves" />
  <canvas
    ref="canvas"
    class="fireworks"
    :class="{ 'fireworks--front': inFront }"
    aria-hidden="true"
  />
  <!-- Always there, so a screen reader announces the greeting when it appears inside. -->
  <div role="status">
    <Transition name="fireworks-greeting">
      <p v-if="greeting" class="fireworks-greeting">{{ t('fireworks.greeting') }}</p>
    </Transition>
  </div>
</template>
