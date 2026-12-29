import { request, requestJson } from '@/services/apiCore'

/** Whether a newer GarageStack release is out, as the API's daily check last found. */
export interface UpdateInfo {
  updateAvailable: boolean
  latestVersion: string | null
  releaseUrl: string | null
}

export type ReleaseSectionKind =
  'upgrade' | 'features' | 'fixes' | 'security' | 'performance' | 'other'

/** One line of a release's notes. The text keeps Markdown's inline marks: see utils/releaseNotes. */
export interface ReleaseNote {
  kind: 'item' | 'subItem' | 'heading' | 'paragraph' | 'code'
  text: string
}

export interface ReleaseSection {
  kind: ReleaseSectionKind
  /** The heading as it was written, for a section of no known kind. */
  heading: string | null
  notes: ReleaseNote[]
}

export interface Release {
  version: string
  /** Its place beside the version that is running. */
  age: 'newer' | 'installed' | 'older'
  title: string | null
  publishedAt: string
  url: string
  intro: string[]
  sections: ReleaseSection[]
}

export interface UpdateOverview {
  /**
   * `off`: the server never asks (UPDATE_CHECK_ENABLED). `unversioned`: this build cannot be
   * compared with a release. `unknown`: GitHub has not answered yet.
   */
  status: 'off' | 'unversioned' | 'unknown' | 'upToDate' | 'available'
  installedVersion: string | null
  latestVersion: string | null
  /** When GitHub last answered. */
  checkedAt: string | null
  /** The last try got no answer; what is listed is from `checkedAt`. */
  checkFailed: boolean
  /** Newest first. */
  releases: Release[]
  /** More newer releases exist than are listed. */
  incomplete: boolean
}

export const updatesApi = {
  get: () => request<UpdateInfo>('/api/updates'),
  releases: () => request<UpdateOverview>('/api/updates/releases'),
  /** Asks GitHub now. The server does so at most once every two minutes. */
  check: () => requestJson<UpdateOverview>('/api/updates/check', 'POST'),
}
