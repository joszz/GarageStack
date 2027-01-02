import { describe, expect, it, vi } from 'vitest'
import { defineComponent, h, onMounted } from 'vue'
import { mount } from '@vue/test-utils'
import type { LeafletMap } from '@/utils/leaflet'
import ChargeSessionLocationMap from '../ChargeSessionLocationMap.vue'

const setView = vi.hoisted(() => vi.fn<LeafletMap['setView']>())
vi.mock('@vue-leaflet/vue-leaflet', () => ({
  LMap: defineComponent({
    name: 'LMap',
    props: { center: { type: Array, required: true }, options: { type: Object, required: true } },
    emits: ['ready'],
    setup(_, { slots, emit }) {
      onMounted(() => emit('ready', { setView }))
      return () => h('div', slots.default?.())
    },
  }),
  LMarker: defineComponent({
    name: 'LMarker',
    props: { latLng: { type: Array, required: true } },
    setup: () => () => h('i'),
  }),
}))
vi.mock('@/composables/useBasemap', () => ({ useBasemap: () => undefined }))
vi.mock('@/composables/useLeafletMap', () => ({
  useLeafletMap: () => ({
    mapInstance: { value: null },
    bindMapReady: (map: LeafletMap, onReady: (ready: LeafletMap) => void) => onReady(map),
  }),
}))

describe('ChargeSessionLocationMap', () => {
  it('shows where the car charged, on a map that stays put', () => {
    const wrapper = mount(ChargeSessionLocationMap, {
      props: { latitude: 52.1, longitude: 5.1, label: 'Where it charged' },
    })

    expect(wrapper.get('.charge-history-map').attributes('aria-label')).toBe('Where it charged')
    expect(wrapper.getComponent({ name: 'LMarker' }).props('latLng')).toEqual([52.1, 5.1])
    expect(setView).toHaveBeenCalledWith([52.1, 5.1], 14, { animate: false })
    // It sits in a list that scrolls: a finger on it must not move the map instead.
    expect(wrapper.getComponent({ name: 'LMap' }).props('options')).toMatchObject({
      dragging: false,
      scrollWheelZoom: false,
      touchZoom: false,
    })
  })
})
