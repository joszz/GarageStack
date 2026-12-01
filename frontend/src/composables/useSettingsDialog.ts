import { readonly, ref } from 'vue'

/** The settings dialog's tabs, in the order it shows them. */
export const SETTINGS_TABS = [
  'general',
  'vehicle',
  'map',
  'phone',
  'notifications',
  'data',
] as const

export type SettingsTab = (typeof SETTINGS_TABS)[number]

// One settings dialog for the whole app: the menu's Settings button holds it, and anything else
// (the account dialog's link to the tokens) asks for it here.
const isOpen = ref(false)
const tab = ref<SettingsTab | null>(null)

/** Opens and closes the settings dialog, on its first tab or on one asked for. */
export function useSettingsDialog() {
  function open(on: SettingsTab | null = null) {
    tab.value = on
    isOpen.value = true
  }

  function close() {
    isOpen.value = false
    tab.value = null
  }

  return { isOpen: readonly(isOpen), tab: readonly(tab), open, close }
}
