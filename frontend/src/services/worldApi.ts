import { apiUrl, buildQuery, request, requestJson, send } from '@/services/apiCore'
import { browserTimeZone } from '@/utils/dates'

/** Mirrors WorldLimits: the server refuses longer texts and heavier photos. */
export const WORLD_NOTE_MAX_LENGTH = 500
export const WORLD_TITLE_MAX_LENGTH = 40
export const WORLD_COLLECTION_NAME_MAX_LENGTH = 40
export const WORLD_PHOTO_MAX_BYTES = 1_000_000

/** A hexagon of about 1 km² the car has been in: see utils/hexGrid for where it lies. */
export interface WorldArea {
  q: number
  r: number
  /** The day the car was first there, as yyyy-mm-dd. */
  firstOn: string
  /** On how many days it has been there. */
  days: number
}

export type TownVisitKind = 'passage' | 'visit'

export interface WorldTownTrip {
  id: number
  startedAt: string
  distanceKm: number
}

/** A town the car has been in. */
export interface WorldTown {
  id: number
  /** In the town's own language. */
  name: string
  region: string | null
  regionCode: string | null
  /** ISO 3166-1, in capitals. */
  countryCode: string | null
  /** Which of the car's regions it is in, in the order it first came there: what its ink goes by. */
  inkIndex: number
  kind: TownVisitKind
  /** The driver said whether it was a visit, rather than how long the car stayed. */
  kindIsManual: boolean
  firstOn: string
  lastOn: string
  visits: number
  days: number
  areaCount: number
  /** Rings of [latitude, longitude], the largest first; null when the map has no boundary. */
  outline: [number, number][][] | null
  note: string | null
  photoId: number | null
  /** The newest trips that brought the car there. */
  trips: WorldTownTrip[]
}

export type WorldFeatKind =
  'areas' | 'distance' | 'longTrip' | 'highest' | 'coast' | 'region' | 'chargeAway' | 'towns'

/** A badge the car earned. */
export interface WorldFeat {
  kind: WorldFeatKind
  /** How many, how far or how high (in metres). */
  value: number | null
  /** For a distance, which comes once for each. */
  unit: 'km' | 'mi' | null
  /** Null when it was before the first trip GarageStack recorded. */
  earnedOn: string | null
  tripId: number | null
  /** When that trip left, which the map finds it by. */
  tripStartedAt: string | null
  /** The town or region it was earned in. */
  town: string | null
}

export interface WorldCollection {
  id: number
  name: string
  townIds: number[]
}

export interface WorldView {
  /** The latitude the hexagons are 1 km² at. */
  gridLatitude: number
  areas: WorldArea[]
  towns: WorldTown[]
  feats: WorldFeat[]
  collections: WorldCollection[]
  /** Trips the server has not read yet: ask again while there are any. */
  tripsPending: number
  /** The car has been where no town is known yet. */
  placesPending: boolean
}

/** What one trip added. */
export interface WorldTripNews {
  newAreas: number
  newTowns: WorldTown[]
  feats: WorldFeat[]
  placesPending: boolean
}

/** How a round of looking up towns went. */
export interface WorldLookup {
  /** False when the server does not look up places at all. */
  available: boolean
  found: number
  pending: boolean
}

/** The scenes a trip's stamp can show, in the order the style choice offers them. */
export const STAMP_STYLES = [
  'classic',
  'coast',
  'mountain',
  'night',
  'border',
  'debut',
  'reunion',
] as const
export type StampStyle = (typeof STAMP_STYLES)[number]

/** Why a trip is in the album. */
export type StampReason =
  'firstVisit' | 'reunion' | 'coast' | 'border' | 'mountain' | 'longest' | 'chosen' | 'badge'

/** A trip as a stamp in the album. */
export interface WorldStamp {
  tripId: number
  startedAt: string
  distanceKm: number
  /** What the driver called it; null shows the town it ended in. */
  title: string | null
  town: string | null
  /** For the postmark: the region's code, or the country's. */
  regionCode: string | null
  style: StampStyle
  /** The scene the trip earned itself. */
  earnedStyle: StampStyle
  photoId: number | null
  notes: string | null
  /** The route in a few points: latitude, longitude, latitude, ... */
  route: number[]
  reason: StampReason
  /** With 'badge' only: a distance comes in km or in mi, and only the reader's own counts. */
  badges: WorldFeat[]
}

export interface WorldAlbum {
  stamps: WorldStamp[]
  /** The styles the car's trips have earned so far. */
  styles: StampStyle[]
}

const base = (vin: string) => `/api/vehicles/${vin}/world`
// The days go by the reader's own clock, as they do in the trip log.
const zone = () => buildQuery({ timeZone: browserTimeZone() })

const putPhoto = (path: string, photo: Blob) =>
  request<{ photoId: number }>(path, {
    method: 'PUT',
    headers: { 'Content-Type': photo.type },
    body: photo,
  })

export const worldApi = {
  get: (vin: string) => request<WorldView>(`${base(vin)}${zone()}`),
  tripNews: (vin: string, tripId: number) =>
    request<WorldTripNews>(`${base(vin)}/trips/${tripId}${zone()}`),
  lookUp: (vin: string, tripId?: number) =>
    requestJson<WorldLookup>(`${base(vin)}/lookup${buildQuery({ tripId })}`, 'POST'),
  setTown: (vin: string, id: number, kind: TownVisitKind | null, note: string | null) =>
    send(`${base(vin)}/towns/${id}`, 'PUT', { kind, note }),
  setTownPhoto: (vin: string, id: number, photo: Blob) =>
    putPhoto(`${base(vin)}/towns/${id}/photo`, photo),
  removeTownPhoto: (vin: string, id: number) => send(`${base(vin)}/towns/${id}/photo`, 'DELETE'),
  album: (vin: string) => request<WorldAlbum>(`${base(vin)}/album${zone()}`),
  setStamp: (vin: string, tripId: number, title: string | null, style: StampStyle | null) =>
    send(`${base(vin)}/album/${tripId}`, 'PUT', { title, style }),
  /** Out of the album, and the star off its trip: a new star puts it back. */
  takeOutStamp: (vin: string, tripId: number) => send(`${base(vin)}/album/${tripId}`, 'DELETE'),
  setStampPhoto: (vin: string, tripId: number, photo: Blob) =>
    putPhoto(`${base(vin)}/album/${tripId}/photo`, photo),
  removeStampPhoto: (vin: string, tripId: number) =>
    send(`${base(vin)}/album/${tripId}/photo`, 'DELETE'),
  photoUrl: (vin: string, id: number) => apiUrl(`${base(vin)}/photos/${id}`),
  addCollection: (vin: string, name: string, townIds: number[]) =>
    requestJson<WorldCollection>(`${base(vin)}/collections`, 'POST', { name, townIds }),
  setCollection: (vin: string, id: number, name: string, townIds: number[]) =>
    requestJson<WorldCollection>(`${base(vin)}/collections/${id}`, 'PUT', { name, townIds }),
  removeCollection: (vin: string, id: number) => send(`${base(vin)}/collections/${id}`, 'DELETE'),
}
