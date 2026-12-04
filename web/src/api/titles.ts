import { apiUrl } from '../config'

export type TitleMediaType = 'movie' | 'tv'

export interface TitleCastMember {
  name: string
  character: string | null
  image_url: string | null
}

/** What `GET /titles/{movie|tv}/{tmdbId}` returns, from Jellyfin when the title is there and from TMDB otherwise. */
export interface TitleInfo {
  tmdb_id: number
  media_type: TitleMediaType
  source: 'jellyfin' | 'tmdb'
  title: string | null
  original_title: string | null
  year: number | null
  release_date: string | null
  first_air_date: string | null
  runtime_minutes: number | null
  certification: string | null
  genres: string[]
  rating: number | null
  vote_count: number | null
  tagline: string | null
  overview: string | null
  directors: string[] | null
  creators: string[] | null
  cast: TitleCastMember[]
  studios: string[] | null
  networks: string[] | null
  backdrop_url: string | null
  poster_url: string | null
  seasons: number | null
  episodes: number | null
  jellyfin_id: string | null
  movie_id: number | null
  series_id: number | null
}

/**
 * How a Jellyfin file was paired with a Telegram collection: the collection's local path is the file, the same name and
 * size, a single-file collection of the same episode (or movie) with exactly the same size, or only a file of the same
 * size elsewhere in the title, which is never paired.
 */
export type FileMatch = 'path' | 'name' | 'size_episode' | 'size_title'

/** The matches certain enough to show a Jellyfin file and its Telegram collection as one version. */
export const PAIRED_MATCHES: readonly FileMatch[] = ['path', 'name', 'size_episode']

/**
 * Whether a Jellyfin file has a copy on Telegram: by name and size, or only a file of the same size under another name,
 * and the collection it pairs with.
 */
export interface UploadedFileCheck {
  name: string
  size: number | null
  uploaded: boolean
  size_match: boolean
  collection_id: number | null
  match: FileMatch | null
}

/** A Jellyfin file to check: its name, size, path as Jellyfin reports it and, for an episode, its numbers. */
export interface UploadedFileQuery {
  name: string
  size: number | null
  path?: string | null
  season?: number | null
  episode?: number | null
}

/** A collection a relink points at its file on disk again. */
export interface RelinkChange {
  collection_id: number
  name: string | null
  season: number | null
  episode: number | null
  old_path: string | null
  new_path: string
}

export type RelinkReason = 'multiple_files' | 'ambiguous' | 'already_linked' | 'no_match' | 'never_linked'

/** A collection a relink leaves as it is, and why. */
export interface RelinkUnresolved {
  collection_id: number
  name: string | null
  season: number | null
  episode: number | null
  local_path: string | null
  reason: RelinkReason
}

/** What `GET`/`POST /titles/{movie|tv}/{tmdbId}/relink` would change or changed. */
export interface RelinkPlan {
  changed: RelinkChange[]
  unresolved: RelinkUnresolved[]
  applied: boolean
}

export class TitleNotFoundError extends Error {}

export async function fetchTitle(mediaType: TitleMediaType, tmdbId: number | string): Promise<TitleInfo> {
  const res = await fetch(`${apiUrl}/titles/${mediaType}/${tmdbId}`)
  if (res.status === 404) throw new TitleNotFoundError(`TMDB ${mediaType} ${tmdbId} not found`)
  if (!res.ok) throw new Error(`Title info unavailable (${res.status})`)
  return res.json()
}

export async function checkUploadedFiles(
  mediaType: TitleMediaType,
  tmdbId: number | string,
  files: UploadedFileQuery[],
): Promise<UploadedFileCheck[]> {
  const res = await fetch(`${apiUrl}/titles/${mediaType}/${tmdbId}/uploaded`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(files),
  })
  if (!res.ok) throw new Error(`Copy check unavailable (${res.status})`)
  return res.json()
}

/** The relink of a title: a dry run, or applied when `apply`. */
export async function relinkTitle(mediaType: TitleMediaType, tmdbId: number | string, apply: boolean): Promise<RelinkPlan> {
  const res = await fetch(`${apiUrl}/titles/${mediaType}/${tmdbId}/relink`, { method: apply ? 'POST' : 'GET' })
  if (!res.ok) {
    const detail = await res.json().then(b => b?.detail as string | undefined).catch(() => undefined)
    throw new Error(detail || `Relink unavailable (${res.status})`)
  }
  return res.json()
}

/** The title page of a TMDB movie or series. */
export const titlePath = (mediaType: TitleMediaType, tmdbId: number | string, anchor?: 'jellyfin' | 'telegram') =>
  `/title/${mediaType}/${tmdbId}${anchor ? `#${anchor}` : ''}`
