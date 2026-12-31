import { describe, expect, it } from 'vitest'
import { createI18n } from 'vue-i18n'
import en from '@/locales/en'
import { chartSummary } from '../chartSummary'

const { t } = createI18n({ legacy: false, locale: 'en', messages: { en } }).global

describe('chartSummary', () => {
  it('names the lowest and highest value of each series and where they are', () => {
    const summary = chartSummary(
      {
        labels: ['Mon', 'Tue', 'Wed'],
        datasets: [
          { label: 'Volts', data: [12.64, null, 12.1] },
          { label: 'kWh', data: [3, 8, 5] },
        ],
      },
      t,
    )

    expect(summary).toBe(
      'Volts: lowest 12.1 (Wed), highest 12.64 (Mon). kWh: lowest 3 (Mon), highest 8 (Tue)',
    )
  })

  it('gives a level drawn straight across once, and leaves out a series without values', () => {
    const summary = chartSummary(
      {
        labels: ['Mon', 'Tue'],
        datasets: [
          { label: 'Low', data: [12, 12] },
          { label: 'Empty', data: [null, null] },
        ],
      },
      t,
    )

    expect(summary).toBe('Low: 12')
  })

  it('reads points as well as plain numbers, with or without a name', () => {
    expect(
      chartSummary(
        {
          labels: ['a', 'b'],
          datasets: [
            {
              data: [
                { x: 0, y: 1 },
                { x: 1, y: 2 },
              ],
            },
          ],
        },
        t,
      ),
    ).toBe('lowest 1 (a), highest 2 (b)')
  })
})
