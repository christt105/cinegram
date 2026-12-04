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

/** Whether a Jellyfin file has a copy on Telegram: by name and size, or only a file of the same size under another name. */
export interface UploadedFileCheck {
  name: string
  size: number | null
  uploaded: boolean
  size_match: boolean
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
  files: { name: string; size: number | null }[],
): Promise<UploadedFileCheck[]> {
  const res = await fetch(`${apiUrl}/titles/${mediaType}/${tmdbId}/uploaded`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(files),
  })
  if (!res.ok) throw new Error(`Copy check unavailable (${res.status})`)
  return res.json()
}

/** The title page of a TMDB movie or series. */
export const titlePath = (mediaType: TitleMediaType, tmdbId: number | string, anchor?: 'jellyfin' | 'telegram') =>
  `/title/${mediaType}/${tmdbId}${anchor ? `#${anchor}` : ''}`
