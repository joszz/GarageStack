import type { WorldFeat, WorldStamp, WorldTown, WorldView } from '@/services/worldApi'

export const town = (over: Partial<WorldTown> = {}): WorldTown => ({
  id: 1,
  name: 'Delft',
  region: 'Zuid-Holland',
  regionCode: 'ZH',
  countryCode: 'NL',
  inkIndex: 0,
  kind: 'visit',
  kindIsManual: false,
  firstOn: '2026-12-12',
  lastOn: '2026-12-13',
  visits: 1,
  days: 2,
  areaCount: 4,
  outline: [
    [
      [52, 4.3],
      [52.05, 4.3],
      [52.05, 4.4],
      [52, 4.4],
    ],
  ],
  note: null,
  photoId: null,
  trips: [{ id: 7, startedAt: '2026-12-12T09:00:00Z', distanceKm: 68.4 }],
  ...over,
})

export const feat = (over: Partial<WorldFeat> = {}): WorldFeat => ({
  kind: 'coast',
  value: null,
  unit: null,
  earnedOn: '2026-12-12',
  tripId: 7,
  tripStartedAt: '2026-12-12T09:00:00Z',
  town: 'Den Haag',
  ...over,
})

export const stamp = (over: Partial<WorldStamp> = {}): WorldStamp => ({
  tripId: 7,
  startedAt: '2026-12-12T09:00:00Z',
  distanceKm: 68.4,
  title: null,
  town: 'Den Haag',
  regionCode: 'ZH',
  style: 'coast',
  earnedStyle: 'coast',
  photoId: null,
  notes: null,
  route: [52.3, 4.9, 52.2, 4.6, 52.08, 4.31],
  reason: 'firstVisit',
  badges: [],
  ...over,
})

export const world = (over: Partial<WorldView> = {}): WorldView => ({
  gridLatitude: 50,
  areas: [
    { q: -2045, r: 4743, firstOn: '2026-11-20', days: 12 },
    { q: -2044, r: 4743, firstOn: '2026-12-12', days: 1 },
  ],
  towns: [town(), town({ id: 2, name: 'Leiden', kind: 'passage', visits: 0 })],
  feats: [feat()],
  collections: [],
  tripsPending: 0,
  placesPending: false,
  ...over,
})
