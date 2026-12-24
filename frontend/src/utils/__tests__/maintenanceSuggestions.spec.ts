import { describe, expect, it } from 'vitest'
import { maintenanceSuggestions } from '../maintenanceSuggestions'

const t = (key: string) => key.replace('maintenance.suggestions.', '')

describe('maintenanceSuggestions', () => {
  it('suggests engine oil only for a car that may have an engine', () => {
    expect(maintenanceSuggestions('bev', [], t)).not.toContain('engineOil')
    expect(maintenanceSuggestions('hev', [], t)).toContain('engineOil')
    expect(maintenanceSuggestions('unknown', [], t)).toContain('engineOil')
  })

  it('leaves out what the car keeps an item for, however it is written', () => {
    const names = maintenanceSuggestions('hev', [' BRAKEFLUID ', 'Something else'], t)

    expect(names).not.toContain('brakeFluid')
    expect(names).toContain('wipers')
  })
})
