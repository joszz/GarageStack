import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import CountBadge from '../CountBadge.vue'

describe('CountBadge', () => {
  it('shows nothing at zero', () => {
    expect(
      mount(CountBadge, { props: { count: 0 } })
        .find('.count-badge')
        .exists(),
    ).toBe(false)
  })

  it('shows the count as a glyph, hidden from a screen reader', () => {
    const badge = mount(CountBadge, { props: { count: 7 } }).get('.count-badge')

    expect(badge.text()).toBe('7')
    expect(badge.attributes('aria-hidden')).toBe('true')
  })

  it('wraps the digits in their own box, which the stylesheet centres on their height', () => {
    const badge = mount(CountBadge, { props: { count: 12 } }).get('.count-badge')

    expect(badge.get('.count-badge__number').text()).toBe('12')
  })

  it('stops at two digits, so it never outgrows its button', () => {
    expect(mount(CountBadge, { props: { count: 99 } }).text()).toBe('99')
    expect(mount(CountBadge, { props: { count: 100 } }).text()).toBe('99+')
  })

  it('takes the alert colour and the corner place when asked', () => {
    const plain = mount(CountBadge, { props: { count: 1 } }).get('.count-badge')
    const bell = mount(CountBadge, { props: { count: 1, alert: true, corner: true } }).get(
      '.count-badge',
    )

    expect(plain.classes()).toEqual(['count-badge'])
    expect(bell.classes()).toEqual(
      expect.arrayContaining(['count-badge--alert', 'count-badge--corner']),
    )
  })
})
