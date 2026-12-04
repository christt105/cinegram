import { ref, computed, onMounted, onUnmounted } from 'vue'
import { apiUrl } from '../config'
import { useNotifications } from './useNotifications'
import { useSystemStatus } from './useSystemStatus'
import { titlePath } from '../api/titles'
import { listWatchedFiles, reidentifyWatchedFiles, type WatchedFile, type WatchedFileStatus } from '../api/cinegram'

// "confirmed"/"corrected" are transient: the server hasn't picked them up and moved them yet,
// so they still belong with what's pending, not with the finished history below.
const PENDING_STATUSES: WatchedFileStatus[] = ['pending', 'notified', 'confirmed', 'corrected']

/** Files seen in the downloads folder, polled every 5 s while the view is mounted. */
export function useWatchedFiles() {
  const notify = useNotifications()
  const { refresh: refreshStatus } = useSystemStatus()
  const files = ref<WatchedFile[]>([])
  const isLoading = ref(false)
  const isReidentifying = ref(false)
  const isRescanning = ref(false)
  let pollInterval: ReturnType<typeof setInterval> | null = null

  const pendingRows = computed(() => files.value.filter(f => PENDING_STATUSES.includes(f.status)))
  const historyRows = computed(() => files.value.filter(f => !PENDING_STATUSES.includes(f.status)))

  const fetchFiles = async () => {
    isLoading.value = true
    try {
      files.value = await listWatchedFiles()
    } catch (error) {
      console.error('Error fetching watched files:', error)
    } finally {
      isLoading.value = false
    }
  }

  const reidentifyAll = async () => {
    isReidentifying.value = true
    try {
      await reidentifyWatchedFiles()
      await fetchFiles()
      refreshStatus()
    } catch (error) {
      console.error('Error re-identifying watched files:', error)
      notify.error('Failed to re-identify watched files.')
    } finally {
      isReidentifying.value = false
    }
  }

  const rescanFolder = async () => {
    isRescanning.value = true
    try {
      const res = await fetch(`${apiUrl}/watch/rescan`, { method: 'POST' })
      if (!res.ok) throw new Error(res.statusText)
      await fetchFiles()
      refreshStatus()
    } catch (error) {
      console.error('Error scanning the downloads folder:', error)
      notify.error('Failed to scan the downloads folder.')
    } finally {
      isRescanning.value = false
    }
  }

  onMounted(() => {
    fetchFiles()
    pollInterval = setInterval(fetchFiles, 5000)
  })

  onUnmounted(() => {
    if (pollInterval) clearInterval(pollInterval)
  })

  return {
    files,
    isLoading,
    isReidentifying,
    isRescanning,
    pendingRows,
    historyRows,
    fetchFiles,
    reidentifyAll,
    rescanFolder
  }
}

const pad = (n: number) => n.toString().padStart(2, '0')

export const guessLabel = (row: WatchedFile) => {
  const title = row.guess_title || 'Unrecognized'
  if (row.guess_season == null) return title
  if (row.guess_episode == null) return `${title} S${pad(row.guess_season)} (season pack)`
  return `${title} S${pad(row.guess_season)}E${pad(row.guess_episode)}`
}

const SOURCE_LABELS: Record<string, string> = {
  filename: 'from the file name',
  folder: 'from the folder name',
  tmdb: 'TMDB title search',
}

/** Where the guess of a watched file came from, in words. */
export const guessSourceLabel = (source: string | null | undefined) =>
  source ? SOURCE_LABELS[source] ?? source : 'no guess yet'

/** What the confidence of a guess means for its source. */
export const confidenceExplanation = (row: WatchedFile) => {
  const percent = Math.round(row.confidence * 100)
  if (!row.guess_tmdb_id) return 'No TMDB title matched the file name. Correct it by hand.'
  if (row.guess_source === 'filename' && row.confidence >= 1) {
    return 'Certain: the file name carries a TMDB id tag, or the identity was set by hand.'
  }
  if (row.guess_source === 'tmdb') {
    return `${percent}% similarity between the title parsed from the file name and the TMDB title. Check it before confirming when it is below 80%.`
  }
  return `${percent}% confidence in the guess.`
}

/**
 * Finds the title page of the title a watched file was identified as when Jellyfin or the Telegram
 * catalogue has it; null when the library has neither.
 */
export function libraryLinker(
  jellyfinItems: readonly any[] | undefined,
  telegramMovies: readonly any[] | undefined,
  telegramSeries: readonly any[] | undefined,
) {
  const pages = new Map<string, string>()
  for (const t of telegramMovies || []) if (t.tmdb_id != null) pages.set(`movie:${t.tmdb_id}`, titlePath('movie', t.tmdb_id))
  for (const t of telegramSeries || []) if (t.tmdb_id != null) pages.set(`tv:${t.tmdb_id}`, titlePath('tv', t.tmdb_id))
  for (const j of jellyfinItems || []) {
    if (j.tmdbId == null) continue
    const mediaType = j.type === 'movie' ? 'movie' : 'tv'
    pages.set(`${mediaType}:${j.tmdbId}`, titlePath(mediaType, j.tmdbId))
  }
  return (row: { guess_tmdb_id?: number | null; guess_media_type?: string | null }) =>
    row.guess_tmdb_id != null && row.guess_media_type ? pages.get(`${row.guess_media_type}:${row.guess_tmdb_id}`) ?? null : null
}
