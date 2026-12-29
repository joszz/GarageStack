<script setup lang="ts">
import { ref, useId } from 'vue'
import { useI18n } from 'vue-i18n'
import { WORLD_PHOTO_MAX_BYTES } from '@/services/worldApi'
import { shrinkPhoto } from '@/utils/photo'

// A photo to put with a town or a trip: picked from the device, made small in the browser, and
// handed on. Shows the one there is, unless the parent shows it itself.
const props = defineProps<{
  /** Where the photo is served, or null without one. */
  url: string | null
  /** What the photo is of, for a screen reader; without it the photo is not shown here. */
  alt?: string
  disabled: boolean
  /**
   * Takes the photo once it is small. A prop rather than an event: making it small takes a moment,
   * and an event of a dialog closed meanwhile would be dropped, photo and all.
   */
  pick: (photo: Blob) => void
}>()
const emit = defineEmits<{ (e: 'remove'): void }>()

const { t } = useI18n()
const id = useId()
const failed = ref(false)
const reading = ref(false)

async function onPick(event: Event) {
  const input = event.target as HTMLInputElement
  const file = input.files?.[0]
  // Emptied, so picking the same file again counts as a change.
  input.value = ''
  if (!file) return
  // For whom it was picked, whatever is on screen by the time it is ready.
  const { pick } = props
  reading.value = true
  failed.value = false
  const photo = await shrinkPhoto(file, WORLD_PHOTO_MAX_BYTES)
  reading.value = false
  if (photo) pick(photo)
  else failed.value = true
}
</script>

<template>
  <div class="world-photo">
    <img v-if="url && alt" class="world-photo__picture" :src="url" :alt="alt" />
    <div class="world-photo__actions">
      <input
        :id="id"
        type="file"
        accept="image/*"
        class="visually-hidden"
        :disabled="disabled || reading"
        @change="onPick"
      />
      <label
        :for="id"
        class="btn btn-outline-secondary btn-sm"
        :class="{ 'world-photo__button--off': disabled || reading }"
      >
        <font-awesome-icon icon="camera" />{{
          url ? t('world.photo.replace') : t('world.photo.add')
        }}
      </label>
      <button
        v-if="url"
        type="button"
        class="btn btn-outline-secondary btn-sm"
        :disabled="disabled"
        @click="emit('remove')"
      >
        <font-awesome-icon icon="trash" />{{ t('world.photo.remove') }}
      </button>
    </div>
    <p v-if="failed" class="text-sm text-danger" role="alert">{{ t('world.photo.failed') }}</p>
  </div>
</template>
