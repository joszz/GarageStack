import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { mount } from '@vue/test-utils'
import { i18n } from '@/i18n'
import PlannerDateTile from '../PlannerDateTile.vue'

const monthOf = (at: Date) =>
  mount(PlannerDateTile, { props: { at } }).find('.planner-date__month').text()

describe('PlannerDateTile', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date(2026, 11, 24, 12))
  })

  afterEach(() => {
    vi.useRealTimers()
    i18n.global.locale.value = 'en'
  })

  it('names the year only when it is not this one', () => {
    expect(monthOf(new Date(2026, 11, 27))).toBe('Dec')
    expect(monthOf(new Date(2027, 0, 14))).toBe('Jan 2027')
  })

  it('puts no word between the month and the year, which the tile has no room for', () => {
    i18n.global.locale.value = 'pt'
    expect(monthOf(new Date(2027, 0, 14))).toBe('jan. 2027')
  })
})
