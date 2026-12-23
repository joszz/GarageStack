<script setup lang="ts">
import type { RecallText } from '@/composables/useRecallTexts'

// One of the RDW's texts, marked as Dutch where the page around it is not, so a screen reader
// reads it as such.
defineProps<{ content: RecallText }>()
</script>

<template>
  <span :lang="content.lang">{{ content.text }}</span>
</template>
