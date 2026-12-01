import { globalIgnores } from 'eslint/config'
import { defineConfigWithVueTs, vueTsConfigs } from '@vue/eslint-config-typescript'
import pluginVue from 'eslint-plugin-vue'
import pluginVitest from '@vitest/eslint-plugin'
import pluginOxlint from 'eslint-plugin-oxlint'
import skipFormatting from 'eslint-config-prettier/flat'

// To allow more languages other than `ts` in `.vue` files, uncomment the following lines:
// import { configureVueProject } from '@vue/eslint-config-typescript'
// configureVueProject({ scriptLangs: ['ts', 'tsx'] })
// More info at https://github.com/vuejs/eslint-config-typescript/#advanced-setup

export default defineConfigWithVueTs(
  {
    name: 'app/files-to-lint',
    files: ['**/*.{vue,ts,mts,tsx}'],
  },

  globalIgnores(['**/dist/**', '**/dist-ssr/**', '**/coverage/**']),

  ...pluginVue.configs['flat/essential'],
  vueTsConfigs.recommended,

  // Styles live in src/assets/*.css (AGENTS.md): no <style> block and no style attribute in a
  // component. A :style binding is left alone: it sets a custom property through the DOM, which
  // the Content-Security-Policy allows.
  {
    name: 'app/styles-in-assets',
    files: ['**/*.vue'],
    rules: {
      'vue/no-restricted-block': [
        'error',
        { element: 'style', message: 'Put the CSS in src/assets/*.css, not in the component.' },
      ],
      'vue/no-restricted-static-attribute': [
        'error',
        { key: 'style', message: 'Use a class from src/assets/*.css, not a style attribute.' },
      ],
    },
  },

  {
    ...pluginVitest.configs.recommended,
    files: ['src/**/__tests__/*'],
  },

  ...pluginOxlint.buildFromOxlintConfigFile('.oxlintrc.json'),

  skipFormatting,
)
