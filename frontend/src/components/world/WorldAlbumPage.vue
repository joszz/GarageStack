<script setup lang="ts">
import { computed, nextTick, ref, useId, useTemplateRef, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import {
  WORLD_TITLE_MAX_LENGTH,
  worldApi,
  type StampStyle,
  type WorldAlbum,
  type WorldStamp,
} from '@/services/worldApi'
import { useConnection } from '@/composables/useConnection'
import { useErrorMessage } from '@/composables/useErrorMessage'
import { useInfiniteScroll } from '@/composables/useInfiniteScroll'
import { usePile } from '@/composables/usePile'
import { useSaveQueue } from '@/composables/useSaveQueue'
import { useUnits } from '@/composables/useUnits'
import { useWorldText } from '@/composables/useWorldText'
import { formatDate, formatTime } from '@/utils/format'
import { memoryOf, STAMP_SCENES } from '@/utils/worldArt'
import ConfirmButton from '@/components/ConfirmButton.vue'
import DetailModal from '@/components/DetailModal.vue'
import TripStamp from './TripStamp.vue'
import WorldPile from './WorldPile.vue'
import WorldPhotoField from './WorldPhotoField.vue'

// The album: the trips worth remembering as stamps, ready made. The server picks them, a star adds
// any other, and each can be taken out. Opening one tells why it is there, and is for whoever wants
// to give it a title, another scene or a photo of their own.
const props = defineProps<{
  vin: string
  album: WorldAlbum
  /** Reads the page again after a change; done once it shows. */
  reload: () => Promise<unknown>
}>()

const { t } = useI18n()
const id = useId()
const connection = useConnection()
const errorMessage = useErrorMessage()
const units = useUnits()
const { badgeName, inMyUnits } = useWorldText()

const badgeOf = (stamp: WorldStamp) => stamp.badges.find(inMyUnits)
// A thousand miles on the odometer is no moment for someone who counts kilometres.
const stamps = computed(() =>
  props.album.stamps.filter((stamp) => stamp.reason !== 'badge' || badgeOf(stamp)),
)
const { open: allShown, canPile, shown, piled } = usePile(stamps)
const { displayItems, sentinelRef, reset } = useInfiniteScroll(shown, 24)
watch(allShown, reset)

// Its title, else where it went, else when it was.
const titleOf = (stamp: WorldStamp) =>
  stamp.title ??
  stamp.town ??
  formatDate(stamp.startedAt, { day: 'numeric', month: 'long', year: 'numeric' })
const photoOf = (stamp: WorldStamp) =>
  stamp.photoId === null ? null : worldApi.photoUrl(props.vin, stamp.photoId)

function reasonOf(stamp: WorldStamp): string {
  const badge = badgeOf(stamp)
  // Where it went may have lost its name, with place names looked up again.
  const town = stamp.town ?? t('world.reasons.there')
  return t(`world.reasons.${stamp.reason}`, { town, name: badge ? badgeName(badge) : '' })
}

const memory = computed(() => memoryOf(stamps.value, new Date()))

const openId = ref<number | null>(null)
const open = computed(() => stamps.value.find((stamp) => stamp.tripId === openId.value) ?? null)
const title = ref('')
const { save, failure, saving } = useSaveQueue(() => props.reload())
const readOnly = computed(() => !connection.reachable)
// The text and the stamp, each on its own: a new object for the same stamp, as every reading of the
// page brings, must not wipe what is being typed.
watch([openId, () => open.value?.title], ([stamp], [before]) => {
  title.value = open.value?.title ?? ''
  if (stamp !== before) failure.value = null
})

/** Changes the stamp of a trip as it is by the time the change has its turn, its dialog closed or not. */
function change(tripId: number, send: (stamp: WorldStamp) => Promise<unknown>) {
  return save(async () => {
    const stamp = stamps.value.find((s) => s.tripId === tripId)
    if (stamp) await send(stamp)
  })
}

// The style it earned is no choice: kept as none, it follows the trip when that is edited.
const chosenStyle = (stamp: WorldStamp, style = stamp.style): StampStyle | null =>
  style === stamp.earnedStyle ? null : style

function saveTitle() {
  const text = title.value.trim() || null
  if (!open.value || text === open.value.title) return
  void change(open.value.tripId, (stamp) =>
    worldApi.setStamp(props.vin, stamp.tripId, text, chosenStyle(stamp)),
  )
}

function setStyle(tripId: number, style: StampStyle) {
  void change(tripId, (stamp) =>
    worldApi.setStamp(props.vin, tripId, stamp.title, chosenStyle(stamp, style)),
  )
}

const setPhoto = (tripId: number) => (photo: Blob) =>
  void change(tripId, () => worldApi.setStampPhoto(props.vin, tripId, photo))

const page = useTemplateRef<HTMLElement>('page')
async function takeOut(tripId: number) {
  if (!(await change(tripId, () => worldApi.takeOutStamp(props.vin, tripId)))) return
  // Another stamp may have been opened while this one was on its way out.
  if (openId.value === tripId) openId.value = null
  // The button that opened it went with the stamp, so the dialog has nowhere to hand the focus back to.
  await nextTick()
  if (!openId.value) page.value?.focus({ preventScroll: true })
}

/** What a trip did to earn a style, with its height in the reader's unit. */
const styleHow = (style: StampStyle) =>
  t(`world.styles.${style}.how`, {
    height: units.value.format('elevation', 500, { decimals: 0, grouped: true }) ?? '',
  })
</script>

<template>
  <section ref="page" class="world-album" tabindex="-1" :aria-label="t('world.tabs.album')">
    <button
      v-if="memory"
      type="button"
      class="world-card world-album__memory"
      @click="openId = memory.stamp.tripId"
    >
      <TripStamp
        class="world-album__memory-stamp"
        :stamp="memory.stamp"
        :photo-url="photoOf(memory.stamp)"
        :title="titleOf(memory.stamp)"
      />
      <span class="world-album__memory-text">
        <span class="text-muted">{{
          memory.years > 0 ? t('world.album.yearsAgo', memory.years) : t('world.album.monthAgo')
        }}</span>
        <strong>{{ titleOf(memory.stamp) }}</strong>
      </span>
      <font-awesome-icon icon="chevron-right" aria-hidden="true" />
    </button>

    <div v-if="stamps.length === 0" class="empty-state empty-state--guide">
      <p>{{ t('world.album.empty') }} {{ t('world.album.how') }}</p>
      <RouterLink class="btn btn-outline-secondary" :to="{ name: 'tripLog' }">
        <font-awesome-icon icon="star" />{{ t('world.album.openLog') }}
      </RouterLink>
    </div>
    <template v-else>
      <ul class="world-album__stamps">
        <li v-for="stamp in displayItems" :key="stamp.tripId">
          <button
            type="button"
            class="world-stamp-button"
            :aria-label="t('world.album.stamp', { title: titleOf(stamp) })"
            @click="openId = stamp.tripId"
          >
            <TripStamp :stamp="stamp" :photo-url="photoOf(stamp)" :title="titleOf(stamp)" />
          </button>
        </li>
      </ul>
      <div ref="sentinelRef" aria-hidden="true" />
      <WorldPile
        v-if="canPile"
        v-slot="{ item }"
        v-model:open="allShown"
        class="world-pile--stamps"
        :items="piled"
        :label="t('world.moreStamps', piled.length)"
      >
        <TripStamp :stamp="item" :photo-url="photoOf(item)" :title="titleOf(item)" />
      </WorldPile>
      <p class="world-album__how text-sm text-muted">{{ t('world.album.how') }}</p>
    </template>

    <DetailModal :open="open !== null" :title="t('world.album.title')" @close="openId = null">
      <article v-if="open" class="stamp-detail" :aria-busy="saving">
        <TripStamp
          class="stamp-detail__stamp"
          :stamp="open"
          :photo-url="photoOf(open)"
          :title="titleOf(open)"
        />
        <div class="stamp-detail__fields">
          <p class="text-muted">
            {{
              formatDate(open.startedAt, {
                weekday: 'long',
                day: 'numeric',
                month: 'long',
                year: 'numeric',
              })
            }}, {{ formatTime(open.startedAt) }}
          </p>
          <p class="stamp-detail__reason">
            <font-awesome-icon icon="wand-magic-sparkles" aria-hidden="true" />{{ reasonOf(open) }}
          </p>
          <p v-if="open.notes" class="stamp-detail__notes">{{ open.notes }}</p>

          <div class="form-group">
            <label :for="`${id}-title`">{{ t('world.album.titleLabel') }}</label>
            <input
              :id="`${id}-title`"
              v-model="title"
              type="text"
              class="form-control"
              :maxlength="WORLD_TITLE_MAX_LENGTH"
              :placeholder="open.town ?? t('world.album.titlePlaceholder')"
              :disabled="readOnly"
              @change="saveTitle"
              @keydown.enter="($event.target as HTMLInputElement).blur()"
            />
          </div>

          <fieldset class="stamp-detail__styles" :disabled="readOnly || open.photoId !== null">
            <legend>{{ t('world.album.style') }}</legend>
            <label
              v-for="style in album.styles"
              :key="style"
              class="stamp-style"
              :class="{ 'stamp-style--chosen': style === open.style }"
              :title="styleHow(style)"
            >
              <input
                type="radio"
                class="visually-hidden"
                :name="`${id}-style`"
                :value="style"
                :checked="style === open.style"
                @change="setStyle(open.tripId, style)"
              />
              <img :src="STAMP_SCENES[style]" alt="" width="56" height="53" />
              <span class="text-xs">{{ t(`world.styles.${style}.name`) }}</span>
            </label>
          </fieldset>
          <p class="text-xs text-muted">
            <template v-if="open.photoId === null">
              {{ t(`world.styles.${open.style}.name`) }}: {{ styleHow(open.style) }}.
              {{ t('world.album.styleHint') }}
            </template>
            <template v-else>{{ t('world.album.stylePhoto') }}</template>
          </p>

          <WorldPhotoField
            :key="open.tripId"
            :url="photoOf(open)"
            :disabled="readOnly"
            :pick="setPhoto(open.tripId)"
            @remove="change(open.tripId, (stamp) => worldApi.removeStampPhoto(vin, stamp.tripId))"
          />
          <p v-if="failure" class="text-sm text-danger" role="alert">{{ errorMessage(failure) }}</p>

          <div class="stamp-detail__actions">
            <RouterLink
              class="btn btn-outline-secondary btn-sm"
              :to="{ name: 'map', query: { trip: open.tripId, at: open.startedAt } }"
            >
              <font-awesome-icon icon="map" />{{ t('world.album.openTrip') }}
            </RouterLink>
            <ConfirmButton
              class="btn-outline-secondary btn-sm"
              icon="trash"
              :disabled="readOnly || saving"
              :label="t('world.album.takeOut')"
              :confirm-label="t('world.album.takeOutConfirm')"
              @confirm="takeOut(open.tripId)"
            />
          </div>
          <p class="text-xs text-muted">{{ t('world.album.takeOutHint') }}</p>
        </div>
      </article>
    </DetailModal>
  </section>
</template>
