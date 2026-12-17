<script setup lang="ts">
import { ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'

// Something to copy: a new token, a calendar link, an address. The field selects itself when
// focused, and the button copies it and says so until the value changes.
const props = defineProps<{
  value: string
  /** What the field holds, for screen readers. */
  label: string
}>()

const { t } = useI18n()
const copied = ref(false)
watch(
  () => props.value,
  () => (copied.value = false),
)

async function copy() {
  try {
    await navigator.clipboard.writeText(props.value)
    copied.value = true
  } catch {
    // No clipboard (plain HTTP, or the browser said no): the field is there to copy by hand.
  }
}
</script>

<template>
  <div class="copy-field">
    <input
      class="form-control"
      readonly
      :value="value"
      :aria-label="label"
      @focus="($event.target as HTMLInputElement).select()"
    />
    <button type="button" class="btn btn-outline-secondary" @click="copy">
      <font-awesome-icon :icon="copied ? 'check' : 'copy'" />
      {{ copied ? t('common.copied') : t('common.copy') }}
    </button>
  </div>
</template>
