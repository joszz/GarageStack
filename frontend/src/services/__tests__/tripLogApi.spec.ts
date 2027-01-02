import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { tripLogApi } from '@/services/tripLogApi'
import { makeResponse, type FetchSpy } from './fetchStub'

describe('tripLogApi', () => {
  const fetchSpy = vi.fn<FetchSpy>()

  beforeEach(() => {
    fetchSpy.mockReset().mockResolvedValue(makeResponse(200, { answered: true }))
    vi.stubGlobal('fetch', fetchSpy)
  })
  afterEach(() => vi.unstubAllGlobals())

  // What goes wrong here is a path, a method or a field name the server does not know.
  it.each([
    ['log', () => tripLogApi.log('VIN1', 'A', 'B'), 'GET', '/log?from=A&to=B', undefined],
    [
      'update',
      () => tripLogApi.update('VIN1', 7, 'business', null),
      'PUT',
      '/7',
      { purpose: 'business', notes: null },
    ],
    [
      'setHidden',
      () => tripLogApi.setHidden('VIN1', 7, true),
      'PUT',
      '/7/hidden',
      { hidden: true },
    ],
    [
      'setFavourite',
      () => tripLogApi.setFavourite('VIN1', 7, true),
      'PUT',
      '/7/favourite',
      { favourite: true },
    ],
    [
      'setDriver',
      () => tripLogApi.setDriver('VIN1', 7, null),
      'PUT',
      '/7/driver',
      { driverId: null },
    ],
    [
      'mergeWithNext',
      () => tripLogApi.mergeWithNext('VIN1', 7),
      'POST',
      '/7/merge-next',
      undefined,
    ],
    ['unjoin', () => tripLogApi.unjoin('VIN1', 7), 'POST', '/7/unjoin', undefined],
    [
      'setPurpose',
      () => tripLogApi.setPurpose('VIN1', [7, 8], 'private'),
      'POST',
      '/purpose',
      { ids: [7, 8], purpose: 'private' },
    ],
    ['elevation', () => tripLogApi.elevation('VIN1', 7), 'GET', '/7/elevation', undefined],
    ['editor', () => tripLogApi.editor('VIN1', 7), 'GET', '/7/editor', undefined],
    ['setPoints', () => tripLogApi.setPoints('VIN1', 7, []), 'PUT', '/7/points', { points: [] }],
    ['resetPoints', () => tripLogApi.resetPoints('VIN1', 7), 'POST', '/7/points/reset', undefined],
    [
      'resolvePlaces',
      () => tripLogApi.resolvePlaces('VIN1', [7], 'nl'),
      'POST',
      '/places',
      { ids: [7], language: 'nl' },
    ],
  ] as const)('%s asks the server as it expects', async (_name, call, method, path, body) => {
    expect(await call()).toEqual({ answered: true })

    const [url, options] = fetchSpy.mock.calls[0]!
    expect(url).toBe(`/api/vehicles/VIN1/trips${path}`)
    expect(options?.method ?? 'GET').toBe(method)
    expect(options?.body ? JSON.parse(options.body as string) : undefined).toEqual(body)
  })
})
