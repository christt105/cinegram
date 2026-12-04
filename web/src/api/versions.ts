import { apiUrl } from '../config'

/** A collection inside a series version; a duplicate repeats a newer collection with the same episode and name. */
export interface VersionCollection {
  id: number
  episode_number: number | null
  name: string | null
  size_bytes: number
  duplicate: boolean
  /** Its local path is a file on disk. */
  on_disk: boolean
  /** It has a local path, but nothing is there. */
  local_missing: boolean
}

/** One version of a season: collections sharing quality, codec and languages, the same notes, or one season pack. */
export interface SeriesVersion {
  key: string
  label: string
  manual: boolean
  kind: 'episodes' | 'pack'
  quality: string | null
  codec: string | null
  audio_languages: string | null
  subtitle_languages: string | null
  episodes: number[]
  size_bytes: number
  collection_ids: number[]
  duplicate_ids: number[]
  duplicate_count: number
  collections: VersionCollection[]
}

/** The versions of one season in default order, with the season's episode numbers in the catalogue. */
export interface SeasonVersions {
  season: number
  episodes: number[]
  versions: SeriesVersion[]
}

export interface PlannedCollection {
  id: number
  episode_number: number | null
  name: string | null
  size_bytes: number
  version_key: string
}

export interface FilledGap {
  episode: number
  version_key: string
  version_label: string
}

/** What downloading one season with a chosen version takes; collections on disk or queued are left out. */
export interface SeasonDownloadPlan {
  season: number
  version_key: string | null
  version_label: string | null
  collections: PlannedCollection[]
  size_bytes: number
  already_on_disk: number[]
  already_queued: number[]
  filled_gaps: FilledGap[]
  skipped_gaps: number[]
  duplicates_skipped: number
}

export interface SeriesDownloadPlan {
  series_id: number
  fill_gaps: boolean
  seasons: SeasonDownloadPlan[]
  collection_count: number
  size_bytes: number
  already_on_disk_count: number
  already_queued_count: number
}

export interface VersionEnqueueResult {
  status: 'ok' | 'ignored'
  message?: string
  enqueued?: number
}

async function send<T>(method: string, path: string, body: unknown, what: string): Promise<T> {
  const res = await fetch(`${apiUrl}${path}`, {
    method,
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
  if (!res.ok) throw new Error(`${what} failed (${res.status})`)
  return res.json()
}

export async function fetchSeriesVersions(seriesId: number | string): Promise<SeasonVersions[]> {
  const res = await fetch(`${apiUrl}/series/${seriesId}/versions`)
  if (!res.ok) throw new Error(`Versions unavailable (${res.status})`)
  return (await res.json()).seasons
}

/** Names every collection of a version; an empty label clears the names, back to automatic grouping. */
export const renameVersion = (seriesId: number | string, season: number, key: string, label: string) =>
  send<SeasonVersions>('POST', `/series/${seriesId}/seasons/${season}/versions/rename`, { key, label }, 'Rename')

/** Moves a collection to the version with this label, or back to its automatic version with null. */
export const moveCollectionToVersion = (collectionId: number, label: string | null) =>
  send<unknown>('PATCH', `/collections/${collectionId}`, { notes: label }, 'Move')

/** The plan for one season (`season` set) or the whole series, with the chosen version of each season. */
export async function fetchDownloadPlan(
  seriesId: number | string,
  choices: Record<number, string>,
  fillGaps: boolean,
  season?: number,
): Promise<SeriesDownloadPlan> {
  const query = new URLSearchParams({ fill_gaps: String(fillGaps) })
  if (season != null) {
    query.set('season', String(season))
    if (choices[season]) query.set('version', choices[season])
  } else {
    for (const [n, key] of Object.entries(choices)) if (key) query.set(`version_${n}`, key)
  }
  const res = await fetch(`${apiUrl}/series/${seriesId}/download-plan?${query}`)
  if (!res.ok) throw new Error(`Download plan unavailable (${res.status})`)
  return res.json()
}

/** Queues what the plan for the same choices takes: one season, or the whole series without `season`. */
export const enqueueVersions = (
  seriesId: number | string,
  choices: Record<number, string>,
  fillGaps: boolean,
  season?: number,
) => season != null
  ? send<VersionEnqueueResult>('POST', `/downloads/enqueue/series/${seriesId}/season/${season}`,
    { version: choices[season] || null, fill_gaps: fillGaps }, 'Enqueue')
  : send<VersionEnqueueResult>('POST', `/downloads/enqueue/series/${seriesId}`,
    { versions: choices, fill_gaps: fillGaps }, 'Enqueue')
