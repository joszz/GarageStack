<script setup lang="ts">
import { computed } from 'vue'
import ReleaseText from './ReleaseText.vue'
import type { ReleaseNote } from '@/services/updatesApi'
import { noteBlocks } from '@/utils/releaseNotes'

// The lines under one heading of a release's notes. They are written in English, whatever the
// app's language, and marked as such for a screen reader.
const props = defineProps<{ notes: readonly ReleaseNote[] }>()

const blocks = computed(() => noteBlocks(props.notes))
</script>

<template>
  <div class="release-notes" lang="en">
    <template v-for="(block, index) in blocks" :key="index">
      <ul v-if="block.kind === 'list'">
        <li v-for="(item, itemIndex) in block.items" :key="itemIndex">
          <ReleaseText :text="item.text" />
          <ul v-if="item.items.length">
            <li v-for="(subItem, subIndex) in item.items" :key="subIndex">
              <ReleaseText :text="subItem" />
            </li>
          </ul>
        </li>
      </ul>
      <pre v-else-if="block.kind === 'code'">{{ block.text }}</pre>
      <p v-else :class="{ 'release-notes__heading': block.kind === 'heading' }">
        <ReleaseText :text="block.text" />
      </p>
    </template>
  </div>
</template>
