import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import ChargeRing from '../carDiagram/ChargeRing.vue'
import { CHARGE_RING, dialArcLength } from '../carDiagram/gaugeDial'

function render(progress: number | null, charging = false) {
  return mount(ChargeRing, { props: { progress, charging } })
}

describe('ChargeRing', () => {
  it('fills the ring by how far the battery is towards where the charge stops', () => {
    const progress = render(0.6).find('.charge-ring__progress')
    expect(Number(progress.attributes('stroke-dashoffset'))).toBeCloseTo(
      dialArcLength(CHARGE_RING) * 0.4,
    )
  })

  it('fills the whole ring for a charge that is done', () => {
    const progress = render(1).find('.charge-ring__progress')
    expect(Number(progress.attributes('stroke-dashoffset'))).toBeCloseTo(0)
  })

  it('draws only the track when the car reports no level', () => {
    const wrapper = render(null)
    expect(wrapper.find('.charge-ring__track').exists()).toBe(true)
    expect(wrapper.find('.charge-ring__progress').exists()).toBe(false)
  })

  describe('the band that fills the rest while charging', () => {
    it('runs from the level to where the charge stops', () => {
      const sweep = render(0.6, true).find('.charge-ring__sweep')
      expect(sweep.attributes('pathLength')).toBe('100')
      expect(Number(sweep.attributes('stroke-dashoffset'))).toBeCloseTo(-60)
      const grow = sweep.find('animate[attributeName="stroke-dasharray"]')
      expect(grow.attributes('values')).toBe('0 100;40 100')
    })

    it('is not there while the car is not charging', () => {
      expect(render(0.6, false).find('.charge-ring__sweep').exists()).toBe(false)
    })

    it('is not there without a level, or with nothing left to fill', () => {
      expect(render(null, true).find('.charge-ring__sweep').exists()).toBe(false)
      expect(render(1, true).find('.charge-ring__sweep').exists()).toBe(false)
    })
  })
})
