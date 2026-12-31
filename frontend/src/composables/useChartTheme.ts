import { computed } from 'vue'
import { useUiSettingsStore } from '@/stores/settingsUi'
import { withAlpha } from '@/utils/color'
import { readToken } from '@/utils/theme'

/** The tokens in main.css a chart draws its lines and bars in. */
export type ChartColor =
  | `--series-${1 | 2 | 3 | 4 | 5 | 6}`
  | '--chart-bar'
  | '--chart-charge'
  | '--chart-elevation'
  | '--chart-12v'

/** The colours Chart.js draws a chart in. */
export interface ChartTheme {
  /** Axis text and legend. */
  text: string
  grid: string
  /** A line or bar's colour, at an opacity for what is filled with it. */
  color: (token: ChartColor, opacity?: number) => string
}

// Chart.js's own defaults, for a document without the stylesheet (unit tests).
const FALLBACK = { text: '#666', grid: 'rgb(0 0 0 / 10%)' }

/**
 * The chart colours of the current theme, from the tokens in main.css. A canvas cannot use CSS
 * variables, so they are read off the document, and read again on every theme switch (the
 * settings store puts the theme on the document before the next render, which is when this is read).
 */
export function useChartTheme() {
  const settings = useUiSettingsStore()
  return computed<ChartTheme>(() => {
    // Read for the dependency: the values come from the stylesheet, not from the setting.
    void settings.effectiveTheme
    void settings.colorTheme
    return {
      text: readToken('--chart-text', FALLBACK.text),
      grid: readToken('--chart-grid', FALLBACK.grid),
      color: (token, opacity) => {
        const color = readToken(token, FALLBACK.text)
        return opacity === undefined ? color : withAlpha(color, opacity)
      },
    }
  })
}
