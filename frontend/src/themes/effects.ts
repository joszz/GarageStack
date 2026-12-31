import { defineAsyncComponent, type Component } from 'vue'
import type { ThemeEffect } from './format'

/** What an effect adds to the app. Loaded only once a theme that names it is chosen. */
interface EffectParts {
  /** Drawn behind every page. */
  backdrop: Component
  /** An entry above the notifications in the menu. */
  menu?: Component
}

export const THEME_EFFECT_PARTS: Record<ThemeEffect, EffectParts> = {
  fireworks: {
    backdrop: defineAsyncComponent(() => import('@/components/themes/FireworksBackdrop.vue')),
    menu: defineAsyncComponent(() => import('@/components/themes/FireworksButton.vue')),
  },
}
