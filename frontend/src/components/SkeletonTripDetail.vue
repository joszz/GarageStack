<script setup lang="ts">
import '@/assets/listDetail.css'
import '@/assets/tripLog.css'

// Distance, duration, average and top speed: the figures every trip has.
const FIGURES = 4
</script>

<template>
  <!-- The top of a trip's detail (TripLogDetail), down to its figures; what follows them differs
       from trip to trip. -->
  <div class="list-detail-item" aria-hidden="true">
    <div class="list-detail-item__header">
      <span class="skeleton skeleton--text-md list-detail-item__title">&nbsp;</span>
      <span class="skeleton skeleton--text-sm text-sm">&nbsp;</span>
    </div>
    <div class="trip-log-detail__ends">
      <span class="skeleton skeleton--text-md"></span>
      <span class="skeleton skeleton--text-md"></span>
    </div>
    <div class="trip-route-map skeleton"></div>
    <div class="detail-figures">
      <div v-for="n in FIGURES" :key="n" class="detail-figure skeleton">
        <div class="detail-figure__label">&nbsp;</div>
        <div class="detail-figure__value">&nbsp;</div>
      </div>
    </div>
  </div>
</template>
