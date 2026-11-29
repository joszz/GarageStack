import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import StatusCard from '../StatusCard.vue'

function mountCard(props: Partial<InstanceType<typeof StatusCard>['$props']> = {}) {
  return mount(StatusCard, {
    props: { icon: 'road', label: 'Business', value: '42.5', unit: 'km', ...props },
    global: { stubs: { FontAwesomeIcon: true } },
  })
}

describe('StatusCard', () => {
  it('draws a share as a bar, named for screen readers', () => {
    const bar = mountCard({ share: 0.25, shareLabel: '25% of the distance' }).find('progress')

    expect((bar.element as HTMLProgressElement).value).toBe(0.25)
    expect(bar.attributes('max')).toBe('1')
    expect(bar.attributes('aria-label')).toBe('25% of the distance')
  })

  it('draws a whole in parts as one bar, each part where the one before it ends', () => {
    const card = mountCard({
      segments: [
        { share: 0.25 },
        { share: 0.5, variant: 'success' },
        { share: 0.25, variant: 'warning' },
      ],
      shareLabel: 'Business 25%, Private 50%, Unclassified 25%',
    })
    const parts = card.findAll('rect')

    expect(card.get('svg').attributes('aria-label')).toBe(
      'Business 25%, Private 50%, Unclassified 25%',
    )
    expect(parts.map((part) => [part.attributes('x'), part.attributes('width')])).toEqual([
      ['0', '25'],
      ['25', '50'],
      ['75', '25'],
    ])
    expect(parts[1]!.classes()).toContain('status-card__segment--success')
    // The parts take the place of a single share's bar.
    expect(card.find('progress').exists()).toBe(false)
  })

  it('draws no bar without a share', () => {
    expect(mountCard().find('progress').exists()).toBe(false)
  })
})
