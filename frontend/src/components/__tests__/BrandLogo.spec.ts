import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import BrandLogo from '../BrandLogo.vue'
import { MARK_CENTRING, MARK_DOTS, MARK_G_PATHS, MARK_INK_VIEW_BOX } from '@/utils/brandMark'

describe('BrandLogo', () => {
  it('reads as one word, with "Stack" in its own span for the accent colour', () => {
    const name = mount(BrandLogo).get('.brand-logo__name')

    expect(name.text()).toBe('GarageStack')
    expect(name.get('.brand-logo__accent').text()).toBe('Stack')
  })

  it('hides the mark from a screen reader, which reads the name instead', () => {
    expect(mount(BrandLogo).get('svg').attributes('aria-hidden')).toBe('true')
  })

  it('draws the G, the S route and both route dots, cropped to the ink without a tile', () => {
    const wrapper = mount(BrandLogo)

    expect(wrapper.findAll('.brand-logo__g')).toHaveLength(MARK_G_PATHS.length)
    expect(wrapper.findAll('.brand-logo__route')).toHaveLength(1)
    expect(wrapper.findAll('.brand-logo__dot')).toHaveLength(MARK_DOTS.length)
    expect(wrapper.get('svg').attributes('viewBox')).toBe(MARK_INK_VIEW_BOX)
    expect(wrapper.find('.brand-logo__tile').exists()).toBe(false)
  })

  it('puts the mark, centred, on the app-icon tile when asked', () => {
    const wrapper = mount(BrandLogo, { props: { tile: true } })

    expect(wrapper.classes()).toContain('brand-logo--tile')
    expect(wrapper.find('.brand-logo__tile').exists()).toBe(true)
    expect(wrapper.get('svg').attributes('viewBox')).toBe('0 0 64 64')
    expect(wrapper.get('svg > g').attributes('transform')).toBe(MARK_CENTRING)
  })

  it('shows what it is given under the name', () => {
    const wrapper = mount(BrandLogo, { slots: { default: '<span class="sub">Sign in</span>' } })

    expect(wrapper.get('.brand-logo__text .sub').text()).toBe('Sign in')
  })
})
