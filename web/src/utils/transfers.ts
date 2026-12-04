import type { DownloadLive, DownloadTaskRow, TransferDirection, UploadTaskRow } from '../api/cinegram'
import { formatDate } from './format'
import { titlePath } from '../api/titles'

export type TransferItem =
  | { direction: 'download'; row: DownloadTaskRow }
  | { direction: 'upload'; row: UploadTaskRow }

export const ACTIVE_STATUSES = ['pending', 'downloading', 'uploading']
export const FINISHED_STATUSES = ['completed', 'failed']

export const VIDEO_EXTENSIONS = ['.mp4', '.mkv', '.avi', '.mov', '.wmv', '.flv', '.webm']

/** The server stores UTC without an offset; read such a timestamp as UTC instead of local time. */
export const serverDate = (value: string): Date =>
  new Date(/[zZ]|[+-]\d\d:?\d\d$/.test(value) ? value : `${value}Z`)

/** "just now", "12 min ago", "3 h ago", "2 days ago". */
export const formatAgo = (value: string, now: number = Date.now()) => {
  const minutes = Math.max(0, Math.floor((now - serverDate(value).getTime()) / 60000))
  if (minutes < 1) return 'just now'
  if (minutes < 60) return `${minutes} min ago`
  const hours = Math.floor(minutes / 60)
  if (hours < 24) return `${hours} h ago`
  const days = Math.floor(hours / 24)
  return `${days} ${days === 1 ? 'day' : 'days'} ago`
}

/** A server timestamp as local "2026-07-18 21:04". */
export const formatServerDate = (value: string | null | undefined) => value ? formatDate(serverDate(value)) : ''

/** "40 s", "12 min", "1 h 5 min", "2 days 3 h". */
export const formatDuration = (ms: number) => {
  const seconds = Math.max(0, Math.round(ms / 1000))
  if (seconds < 60) return `${seconds} s`
  const minutes = Math.floor(seconds / 60)
  if (minutes < 60) return `${minutes} min`
  const hours = Math.floor(minutes / 60)
  if (hours < 24) return minutes % 60 ? `${hours} h ${minutes % 60} min` : `${hours} h`
  const days = Math.floor(hours / 24)
  return `${days} ${days === 1 ? 'day' : 'days'}${hours % 24 ? ` ${hours % 24} h` : ''}`
}

export const durationOf = (row: { created_at: string; completed_at: string | null }) =>
  row.completed_at ? formatDuration(serverDate(row.completed_at).getTime() - serverDate(row.created_at).getTime()) : null

export const fileNameOf = (path: string) => path.split('/').filter(Boolean).pop() ?? path

const isVideoPath = (path: string) => VIDEO_EXTENSIONS.some(ext => path.toLowerCase().endsWith(ext))

const pad = (n: number | null | undefined) => String(n ?? 0).padStart(2, '0')

/** What the task transfers, in words: "Movie", "Episode S01E03", "Season 1 pack", "Series". */
export const kindLabel = (item: TransferItem): string => {
  if (item.direction === 'download') {
    const row = item.row
    if (row.media_type === 'movie') return 'Movie'
    if (row.media_type === 'episode') return `Episode S${pad(row.season_number)}E${pad(row.episode_number)}`
    if (row.media_type === 'season') return `Season ${row.season_number ?? '?'} pack`
    return 'Collection'
  }
  const row = item.row
  if (row.media_type === 'movie') return 'Movie'
  if (row.series_title && row.jellyfin_link_id === row.jellyfin_id) return 'Series'
  return isVideoPath(row.path) ? 'Episode' : 'Season'
}

/** The title the task is known by; an upload of part of a series is prefixed with the series. */
export const titleOf = (item: TransferItem): string => {
  if (item.direction === 'download') return item.row.title || `Collection ${item.row.collection_id}`
  const row = item.row
  const title = row.title || 'Unknown media'
  if (row.series_title && row.series_title !== title) return `${row.series_title}: ${title}`
  return row.year && row.media_type === 'movie' ? `${title} (${row.year})` : title
}

/**
 * The page the task belongs to: the title page when the task knows its TMDB id, otherwise the old
 * catalogue or Jellyfin route, which sends titles with a TMDB id on to their title page.
 */
export const linkOf = (item: TransferItem): string | null => {
  if (item.direction === 'download') {
    const row = item.row
    if (row.tmdb_id != null && row.title_media_type) return titlePath(row.title_media_type, row.tmdb_id)
    if (row.movie_id != null) return `/item/movies/${row.movie_id}`
    if (row.series_id != null) return `/item/series/${row.series_id}`
    return null
  }
  const row = item.row
  if (row.tmdb_id != null) return titlePath(row.media_type === 'movie' ? 'movie' : 'tv', row.tmdb_id)
  if (!row.jellyfin_link_id) return null
  return `/jellyfin/${row.media_type === 'movie' ? 'movies' : 'series'}/${row.jellyfin_link_id}`
}

export const keyOf = (item: TransferItem) => `${item.direction}-${item.row.id}`

/** Tasks of one title and season share a key; others get their own. */
export const groupKeyOf = (item: TransferItem): string => {
  if (item.direction === 'download') {
    const row = item.row
    if (row.series_id != null) return `download-series-${row.series_id}-season-${row.season_number ?? 'x'}`
    if (row.movie_id != null) return `download-movie-${row.movie_id}`
    return keyOf(item)
  }
  return `upload-${item.row.jellyfin_link_id || item.row.id}`
}

/** The name of a group of tasks, from its first one: "Frieren - Season 1", or the title. */
export const groupTitleOf = (item: TransferItem): string => {
  if (item.direction === 'download' && item.row.series_id != null) {
    const series = item.row.title.replace(/ - S\d+(E\d+)?$/, '')
    return item.row.season_number != null ? `${series} - Season ${item.row.season_number}` : series
  }
  if (item.direction === 'upload' && item.row.series_title) return item.row.series_title
  return titleOf(item)
}

export const directionWords: Record<TransferDirection, { noun: string; plural: string; path: string }> = {
  download: { noun: 'download', plural: 'downloads', path: 'Telegram → Jellyfin' },
  upload: { noun: 'upload', plural: 'uploads', path: 'Jellyfin → Telegram' },
}

export const statusWords: Record<string, string> = {
  pending: 'Queued',
  downloading: 'Downloading',
  uploading: 'Uploading',
  completed: 'Completed',
  failed: 'Failed',
}

/** The phase label and bar percentage of a running download: bytes while fetching, 7z's percent while extracting. */
export const liveProgress = (live: DownloadLive) => {
  if (live.phase === 'extracting') return { label: 'Extracting', percent: live.extract_percent ?? 0 }
  if (live.phase === 'moving') return { label: 'Moving to library', percent: 100 }
  const percent = live.bytes_total > 0 ? Math.min(100, Math.floor(live.bytes_done * 100 / live.bytes_total)) : 0
  const label = live.part_count > 1 ? `Downloading part ${live.part}/${live.part_count}` : 'Downloading'
  return { label, percent }
}
