<script setup lang="ts">
import { computed } from 'vue'
import { parseInline, type TextPart } from '@/utils/releaseNotes'

// A line of release notes with its bold, code and links drawn. The notes come from outside, so they
// are drawn as text in elements of our own, never as HTML.
const props = defineProps<{ text: string }>()

const parts = computed(() => parseInline(props.text))

function elementOf(part: TextPart) {
  if (part.href) return 'a'
  if (part.code) return 'code'
  if (part.strong) return 'strong'
  return part.emphasis ? 'em' : 'span'
}
</script>

<template>
  <component
    :is="elementOf(part)"
    v-for="(part, index) in parts"
    :key="index"
    :href="part.href"
    :target="part.href && '_blank'"
    :rel="part.href && 'noopener noreferrer'"
    >{{ part.text }}</component
  >
</template>
