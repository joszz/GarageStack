import { defineComponent, h, type Component } from 'vue'
import { provideSettingsDrafts } from '@/composables/useSettingsDrafts'

/** A setting inside the Save it belongs to, as the settings dialog has it, for a test to press. */
export function withSettingsDrafts(setting: Component, props: Record<string, unknown> = {}) {
  let drafts!: ReturnType<typeof provideSettingsDrafts>
  const host = defineComponent({
    setup() {
      drafts = provideSettingsDrafts()
      return () => h(setting, props)
    },
  })
  return { host, drafts: () => drafts }
}
