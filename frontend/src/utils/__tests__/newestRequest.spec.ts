import { describe, expect, it } from 'vitest'
import { newestRequest } from '../newestRequest'

describe('newestRequest', () => {
  it('counts only the request started last', () => {
    const requests = newestRequest()
    const first = requests.start()
    expect(first()).toBe(true)

    const second = requests.start()
    expect(first()).toBe(false)
    expect(second()).toBe(true)
  })

  it('counts none once they are dropped, until the next', () => {
    const requests = newestRequest()
    const dropped = requests.start()
    requests.drop()
    expect(dropped()).toBe(false)
    expect(requests.start()()).toBe(true)
  })

  it('keeps one count per caller', () => {
    const mine = newestRequest().start()
    newestRequest().start()
    expect(mine()).toBe(true)
  })
})
