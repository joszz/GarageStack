import { describe, expect, it } from 'vitest'
import { isServerDown } from '../serverDown'

const answer = (status: number, contentType?: string) =>
  new Response(null, { status, headers: contentType ? { 'Content-Type': contentType } : {} })

describe('isServerDown', () => {
  it.each([502, 503, 504])('takes a proxy saying %i as a server that is down', (status) => {
    expect(isServerDown(answer(status, 'text/html'))).toBe(true)
    expect(isServerDown(answer(status))).toBe(true)
  })

  it("takes the API's own refusal as an answer", () => {
    expect(isServerDown(answer(503, 'application/problem+json; charset=utf-8'))).toBe(false)
  })

  it.each([200, 401, 404, 500])('takes %i as an answer', (status) => {
    expect(isServerDown(answer(status))).toBe(false)
  })
})
