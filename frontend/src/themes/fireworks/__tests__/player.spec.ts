import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { FireworksPlayer } from '../player'

function canvasOf(width: number, height: number) {
  const canvas = document.createElement('canvas')
  Object.defineProperty(canvas, 'clientWidth', { value: width })
  Object.defineProperty(canvas, 'clientHeight', { value: height })
  const context = {
    setTransform: vi.fn<() => void>(),
    clearRect: vi.fn<() => void>(),
    beginPath: vi.fn<() => void>(),
    moveTo: vi.fn<() => void>(),
    lineTo: vi.fn<() => void>(),
    stroke: vi.fn<() => void>(),
  }
  return { canvas, context }
}

describe('FireworksPlayer', () => {
  beforeEach(() => {
    vi.useFakeTimers()
  })
  afterEach(() => {
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  it('draws while there is something in the sky, then stops asking for frames', () => {
    const { canvas, context } = canvasOf(400, 300)
    canvas.getContext = (() => context) as unknown as typeof canvas.getContext
    const onIdle = vi.fn<() => void>()
    const player = new FireworksPlayer(canvas, ['#ffffff'], true, onIdle)
    expect(vi.getTimerCount()).toBe(0)

    player.play([{ at: 0, burst: 'peony' }])
    vi.advanceTimersByTime(1500)
    expect(context.stroke).toHaveBeenCalled()
    expect(onIdle).not.toHaveBeenCalled()

    vi.advanceTimersByTime(6000)
    expect(onIdle).toHaveBeenCalledOnce()
    expect(vi.getTimerCount()).toBe(0)
  })

  it('does without fireworks where there is no canvas to draw on', () => {
    const { canvas } = canvasOf(400, 300)
    canvas.getContext = () => null
    const player = new FireworksPlayer(canvas, ['#ffffff'], true, vi.fn<() => void>())

    player.play([{ at: 0 }])
    expect(vi.getTimerCount()).toBe(0)
  })
})
