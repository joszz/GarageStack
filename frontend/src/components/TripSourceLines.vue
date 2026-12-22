<script setup lang="ts">
import '@/assets/tripLines.css'
import { LPolyline } from '@vue-leaflet/vue-leaflet'
import type { LatLng } from '@/utils/geo'

// The stretches of a route the car did not report, drawn over it inside a map: dashed where
// nobody saw the car drive, dotted where the phone's GPS filled in. See utils/tripSources.
defineProps<{
  added: readonly LatLng[][]
  phone: readonly LatLng[][]
}>()
</script>

<template>
  <LPolyline
    v-for="(run, i) in added"
    :key="`added-${i}`"
    :lat-lngs="run"
    class-name="trip-added-line"
    :weight="5"
    dash-array="6 8"
    :interactive="false"
  />
  <LPolyline
    v-for="(run, i) in phone"
    :key="`phone-${i}`"
    :lat-lngs="run"
    class-name="trip-phone-line"
    :weight="5"
    dash-array="2 8"
    :interactive="false"
  />
</template>
