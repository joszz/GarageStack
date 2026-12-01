import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import RefreshBar from '../RefreshBar.vue'

const bar = (wrapper: ReturnType<typeof mount>) => wrapper.get('.refresh-bar')

beforeEach(() => {
  vi.useFakeTimers()
})

afterEach(() => {
  vi.useRealTimers()
})

describe('RefreshBar', () => {
  it('stays out of sight while nothing is fetched, and from screen readers always', () => {
    const wrapper = mount(RefreshBar, { props: { active: false } })

    expect(bar(wrapper).classes()).toEqual(['refresh-bar'])
    expect(bar(wrapper).attributes('aria-hidden')).toBe('true')
  })

  it('runs while a fetch is out, then fills and fades once it is in', async () => {
    const wrapper = mount(RefreshBar, { props: { active: false } })

    await wrapper.setProps({ active: true })
    expect(bar(wrapper).classes()).toContain('refresh-bar--running')

    await wrapper.setProps({ active: false })
    expect(bar(wrapper).classes()).toContain('refresh-bar--done')

    vi.advanceTimersByTime(500)
    await wrapper.vm.$nextTick()
    expect(bar(wrapper).classes()).toEqual(['refresh-bar'])
  })

  it('runs again for a fetch that starts while the last one fades', async () => {
    const wrapper = mount(RefreshBar, { props: { active: true } })
    await wrapper.setProps({ active: false })

    await wrapper.setProps({ active: true })
    vi.advanceTimersByTime(500)
    await wrapper.vm.$nextTick()

    expect(bar(wrapper).classes()).toContain('refresh-bar--running')
  })

  it('runs from the start for a fetch already out when it appears', () => {
    // The menu shut while a fetch was still out.
    expect(bar(mount(RefreshBar, { props: { active: true } })).classes()).toContain(
      'refresh-bar--running',
    )
  })
})
