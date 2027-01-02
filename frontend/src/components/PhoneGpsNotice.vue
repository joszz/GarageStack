<script setup lang="ts">
import { onMounted } from 'vue'
import { usePhoneGpsStatus } from '@/composables/usePhoneGpsStatus'

// Says that trips are waiting for the phone's positions, and why. Nothing while none wait.
const { paused, waitingTrips, message, refresh } = usePhoneGpsStatus()
onMounted(refresh)
</script>

<template>
  <div v-if="paused && waitingTrips > 0" class="page-notice" role="status">
    <font-awesome-icon icon="location-dot" aria-hidden="true" />
    <span class="page-notice__text">{{ message }}</span>
  </div>
</template>
