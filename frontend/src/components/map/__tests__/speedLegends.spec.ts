import { beforeEach, describe, expect, it } from 'vitest'
import { mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import type { SpeedLimitSummary } from '@/utils/speedLimits'
import { useUiSettingsStore } from '@/stores/settingsUi'
import SpeedLegend from '../SpeedLegend.vue'
import SpeedLimitLegend from '../SpeedLimitLegend.vue'

const global = {
  plugins: [createI18n({ legacy: false, locale: 'en', messages: { en } })],
  stubs: { FontAwesomeIcon: true },
}

beforeEach(() => setActivePinia(createPinia()))

describe('SpeedLegend', () => {
  const ticks = () =>
    mount(SpeedLegend, { global })
      .findAll('.speed-legend__labels span')
      .map((tick) => tick.text())

  it('labels the colours in the unit the browser shows', () => {
    expect(ticks()).toEqual(['0', '50', '90', '130+ km/h'])

    useUiSettingsStore().units.distance = 'mi'
    expect(ticks()).toEqual(['0', '31', '56', '81+ mph'])
  })
})

describe('SpeedLimitLegend', () => {
  const driven: SpeedLimitSummary = {
    totalKm: 40,
    knownKm: 30,
    overKm: 3,
    maxOverKph: 12,
    maxOverLimitKph: 80,
  }
  const text = (summary: SpeedLimitSummary, coloured = true) =>
    mount(SpeedLimitLegend, { props: { summary, coloured }, global }).text()

  it('adds up what was over the limit, of the roads whose limit is known', () => {
    const shown = text(driven)

    expect(shown).toContain('10%')
    expect(shown).toContain('3')
    expect(shown).toContain('12 km/h')
    expect(shown).toContain('75%')
  })

  it('says when nothing was over it', () => {
    expect(text({ ...driven, overKm: 0, maxOverKph: 0 })).toContain(en.trips.speedLimitNoneOver)
  })

  it('divides nothing by nothing for a trip without any distance', () => {
    expect(
      text({ totalKm: 0, knownKm: 0, overKm: 0, maxOverKph: 0, maxOverLimitKph: null }),
    ).not.toContain('NaN')
  })

  it('says why a trip keeps its own colour where no road has a limit', () => {
    const shown = text({ ...driven, knownKm: 0 }, false)

    expect(shown).toContain(en.trips.speedLimitUnmapped)
    expect(shown).not.toContain(en.trips.speedLimitUnder)
  })
})
