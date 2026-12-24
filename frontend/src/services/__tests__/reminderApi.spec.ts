import { afterEach, describe, expect, it, vi } from 'vitest'
import { reminderApi } from '../reminderApi'
import { makeResponse, type FetchSpy } from './fetchStub'
import { reminder } from './reminderFixtures'

afterEach(() => vi.unstubAllGlobals())

describe('reminderApi', () => {
  it('asks the endpoint of the car, by what is to be done', async () => {
    const fetchSpy = vi.fn<FetchSpy>(() => Promise.resolve(makeResponse(200, { next: null })))
    vi.stubGlobal('fetch', fetchSpy)
    const { id, ...fields } = reminder({ id: 4 })

    await reminderApi.list('VIN1')
    await reminderApi.create('VIN1', fields)
    await reminderApi.update('VIN1', id, fields)
    await reminderApi.done('VIN1', id)
    await reminderApi.delete('VIN1', id)

    expect(fetchSpy.mock.calls.map(([url, options]) => [options?.method ?? 'GET', url])).toEqual([
      ['GET', '/api/vehicles/VIN1/reminders'],
      ['POST', '/api/vehicles/VIN1/reminders'],
      ['PUT', '/api/vehicles/VIN1/reminders/4'],
      ['POST', '/api/vehicles/VIN1/reminders/4/done'],
      ['DELETE', '/api/vehicles/VIN1/reminders/4'],
    ])
    expect(JSON.parse(fetchSpy.mock.calls[1]![1]!.body as string)).toEqual(fields)
  })
})
