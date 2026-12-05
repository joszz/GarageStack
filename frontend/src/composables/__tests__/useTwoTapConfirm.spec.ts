import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { mount } from '@vue/test-utils'
import { CONFIRM_WINDOW_MS, useTwoTapConfirm } from '../useTwoTapConfirm'

function withConfirm() {
  const result: { confirm: ReturnType<typeof useTwoTapConfirm> | null } = { confirm: null }
  const wrapper = mount(
    defineComponent({
      setup() {
        result.confirm = useTwoTapConfirm()
        return () => h('div')
      },
    }),
  )
  return { confirm: result.confirm!, wrapper }
}

describe('useTwoTapConfirm', () => {
  beforeEach(() => vi.useFakeTimers())
  afterEach(() => vi.useRealTimers())

  it('arms on the first tap and goes ahead on the second', () => {
    const { confirm } = withConfirm()

    expect(confirm.tap()).toBe(false)
    expect(confirm.armed.value).toBe(true)
    expect(confirm.tap()).toBe(true)
    expect(confirm.armed.value).toBe(false)
  })

  it('lapses when the second tap does not come in time', () => {
    const { confirm } = withConfirm()

    confirm.tap()
    vi.advanceTimersByTime(CONFIRM_WINDOW_MS)

    expect(confirm.armed.value).toBe(false)
    expect(confirm.tap()).toBe(false)
  })

  // A phone moves no focus on a tap, so only this keeps two buttons from waiting at once.
  it('arming another one anywhere in the app disarms the first', () => {
    const first = withConfirm().confirm
    const second = withConfirm().confirm

    first.tap()
    expect(second.tap()).toBe(false)

    expect(first.armed.value).toBe(false)
    expect(second.armed.value).toBe(true)
    expect(first.tap()).toBe(false)
  })

  it('leaves another armed one alone when it disarms itself', () => {
    const first = withConfirm().confirm
    const second = withConfirm().confirm

    second.tap()
    first.disarm()

    expect(second.armed.value).toBe(true)
  })

  it('disarms and stops its timer with the component', () => {
    const { confirm, wrapper } = withConfirm()
    confirm.tap()

    wrapper.unmount()

    expect(confirm.armed.value).toBe(false)
    expect(vi.getTimerCount()).toBe(0)
  })
})
